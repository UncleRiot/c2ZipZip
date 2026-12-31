using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR MAIN_RUNS: starting and canceling jobs, history, logs and live values.
public partial class MainWindow
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly RcloneFeed _rclone = new();
    private readonly Dictionary<Guid, ActivityWindow> _activity = [];
    private bool _closeWhenStopped;

    private List<HistoryRow> SelectedHistories => Chosen(OverviewTab.IsChecked == true ? _overviewGrid ?? DayRuns : Histories);
    private HistoryRow? SelectedHistory => Only(SelectedHistories);

    private static List<HistoryRow> Chosen(DataGrid grid) => grid.SelectedItems.OfType<HistoryRow>().ToList();
    private static HistoryRow? Only(List<HistoryRow> rows) => rows.Count == 1 ? rows[0] : null;

    private void InitializeRuns()
    {
        _rclone.Enabled = _settings.ConnectRclone;
        _timer.Tick += (_, _) => OnTick();
        var syncTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        syncTimer.Tick += (_, _) => ShowSync();
        syncTimer.Start();
        // A job can become overdue while the program stays open.
        var ageTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        ageTimer.Tick += (_, _) => { foreach (var row in Jobs.Items.OfType<JobRow>()) row.Refresh(); };
        ageTimer.Start();
        _runner.Changed += OnRunsChanged;
        Closing += OnClosing;
        DropFinishedRestores();
        ShowHistory();
    }

    private void OnRunsChanged()
    {
        _timer.IsEnabled = _runner.IsBusy;
        DropFinishedRestores();
        ShowJobs();
        ShowHistory();
        foreach (var row in Storages.Items.OfType<StorageRow>()) row.Refresh();
        // Free space changes with a run.
        if (!_runner.IsBusy) ShowStorages();
        // Not during a run: its catalog is being written.
        if (!_runner.IsBusy) ShowSets();
        foreach (var window in _activity.Values) window.Refresh();
        if (_runner.SaveError is { } error) Ui.Warn(this, L.Text("SaveFailed", error));
    }

    // A check mark would be early while this app is still writing to the storage.
    private StorageSync SyncOf(StorageTarget storage)
    {
        var sync = StorageSync.Of(_rclone.Latest, storage.Path);
        return sync.State == SyncState.Idle && _runner.Current?.Record is { Restore: null } writing && writing.StorageId == storage.Id ? sync with { State = SyncState.Upload } : sync;
    }

    private void ShowSync()
    {
        TrackUploads();
        TickVerify();
        foreach (var row in Storages.Items.OfType<StorageRow>()) row.Sync = SyncOf(row.Target);
        foreach (var (job, window) in _activity)
            window.ShowSync(_rclone.Enabled && _data.Jobs.FirstOrDefault(j => j.Id == job) is { } definition
                && _data.Storages.FirstOrDefault(s => s.Id == definition.StorageId) is { } storage && IsCloud(storage) ? SyncOf(storage) : null);
    }

    private void OnTick()
    {
        _runner.Current?.Sync();
        foreach (var row in Jobs.Items.OfType<Row>().Where(r => r is JobRow or RestoreRow)) row.Refresh();
        foreach (var row in _historyRows.Where(r => r.StatusKey == RunStatus.Running)) row.Refresh();
        foreach (var window in _activity.Values) window.Refresh();
        RefreshCommands();
    }

    private void ShowHistory()
    {
        var rows = _runner.History.Select(r => new HistoryRow(r, _data.Storages.FirstOrDefault(s => s.Id == r.StorageId)))
            .Concat(_uploads.Where(u => u.Complete && (_settings.LogDays <= 0 || u.Ended is not { } ended || ended > DateTimeOffset.Now.AddDays(-_settings.LogDays)
                || _runner.History.Any(r => r.Id == u.RunId))).Select(u => (HistoryRow)new UploadHistoryRow(u, _runner.History.FirstOrDefault(r => r.Id == u.RunId), _data.Storages.FirstOrDefault(s => s.Id == u.StorageId))))
            .OrderByDescending(r => r.Sort).ToList();
        _historyRows = rows;
        FillHistory(Histories, rows);
        ShowOverview();
        NoHistoryHint.Visibility = rows.Count == 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        HistoriesTitle.Text = rows.Count == 1 ? L.Text("HistoriesTitleOne") : L.Text("HistoriesTitle", rows.Count);
        RefreshCommands();
    }

    // "Run now" on the job itself means incremental; without a full backup the engine runs a full one.
    private void RunJob()
    {
        if (SelectedVerify is { } check) { RequestVerify(check.Verify, _runner.Last(check.Verify.JobId), trusted: false, manual: true); ShowJobs(); return; }
        if (SelectedRestore is { } restore) { StartRestore(restore.Restore); return; }
        if (SelectedJob is not { Target: { } storage } row) return;
        _expanded.Add(row.Job.Id);
        bool keepIncremental = false;
        // Only the incremental line asks; starting the job itself decides on its own.
        if (row.Type == RunType.Incremental && new BackupEngine(AppFolders.Resolve(_folders.Catalog), _settings.NameScheme).AskBeforeFull(row.Job, storage, DateTime.Now) is { } question)
        {
            if (MessageWindow.Choose(this, question, L.Text("JobTypeFull"), L.Text("JobTypeIncremental")) is not { } full) return;
            keepIncremental = !full;
        }
        _runner.Start(row.Job, storage, row.Job.Mirror ? RunType.Mirror : row.Type ?? RunType.Incremental, keepIncremental, IsCloud(storage));
    }

    private bool CanRun => SelectedRestore is { } r ? r.Target is not null && !_runner.IsActive(r.Restore.Id) : SelectedVerify is { } v ? _live?.Verify != v.Verify : SelectedJob is { Target: not null } row && !_runner.IsActive(row.Job.Id);
    private bool CanCancel => SelectedRestore is { } r ? _runner.IsActive(r.Restore.Id) : SelectedVerify is { } v ? VerifyOpen(v.Verify)
        : SelectedJob is { } row && _runner.IsActive(row.Job.Id) || OpenUploads().Count > 0;
    private bool CanChange => SelectedRestore is { } r ? !_runner.IsActive(r.Restore.Id) : SelectedVerify is { } v ? _live?.Verify != v.Verify : SelectedJob is { } row && !_runner.IsActive(row.Job.Id);

    private void CancelRun()
    {
        if (SelectedRestore is { } restore)
        {
            if (Ui.Confirm(this, L.Text("ConfirmCancel", restore.Name))) _runner.Cancel(restore.Restore.Id);
        }
        else if (SelectedVerify is { } check) CancelVerify(check.Verify);
        else if (SelectedJob is { } row && _runner.IsActive(row.Job.Id))
        {
            if (Ui.Confirm(this, L.Text("ConfirmCancel", row.Job.Name))) _runner.Cancel(row.Job.Id);
        }
        else CancelUploads(OpenUploads());
    }

    private static bool IsFinished(HistoryRow? row) => row is { StatusKey: not RunStatus.Running };

    private void ViewLog(System.Windows.Window owner, HistoryRow? row)
    {
        if (row is not null) OpenLog(owner, row.Record, _runner.LogPath(row.Record));
    }

    public static void OpenLog(System.Windows.Window owner, RunRecord record, string file)
    {
        if (record.LogFile.Length == 0 || !File.Exists(file)) { Ui.Warn(owner, L.Text("LogMissing")); return; }
        try { new LogWindow(record, File.ReadAllText(file)) { Owner = owner }.ShowDialog(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(owner, ex.Message); }
    }

    private void DeleteHistory(System.Windows.Window owner, List<HistoryRow> selected)
    {
        var rows = selected.Where(IsFinished).ToList();
        if (rows.Count == 0) return;
        if (rows is [UploadHistoryRow single]) { RemoveUpload(single.Task, owner); return; }
        if (!Ui.Confirm(owner, rows.Count == 1 ? L.Text("ConfirmDeleteHistory") : L.Text("ConfirmDeleteHistories", rows.Count))) return;
        foreach (var row in rows)
        {
            if (row is UploadHistoryRow upload) { DropUpload(upload.Task); continue; }
            _uploads.RemoveAll(u => u.RunId == row.Record.Id);
            _runner.Remove(row.Record);
        }
        SaveUploads();
        ShowJobs();
        ShowHistory();
    }

    private void ShowActivity(Guid jobId, string jobName)
    {
        if (_activity.TryGetValue(jobId, out var open)) { open.Activate(); return; }
        var window = new ActivityWindow(_runner, jobId, jobName) { Owner = this };
        AttachHistoryMenu(window, window.Runs, () => { ShowHistory(); window.Refresh(); });
        _activity[jobId] = window;
        window.Closed += (_, _) => _activity.Remove(jobId);
        window.Show();
    }

    private void OnHistoryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!OnRow(e) || SelectedHistory is not { } row) return;
        if (row.StatusKey == RunStatus.Running && !row.Record.Verify) ShowActivity(row.Record.JobId, row.Record.JobName);
        else OpenLog(this, row.Record, _runner.LogPath(row.Record));
    }

    private void OnHistoriesKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) DeleteHistory(this, SelectedHistories);
        else if (e.Key == Key.Enter && SelectedHistory is { } row) { e.Handled = true; OpenEntry(this, row); }
    }
    private void OnHistorySelected(object sender, SelectionChangedEventArgs e) => RefreshCommands();

    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_runner.IsBusy) return;
        e.Cancel = true;
        if (_closeWhenStopped) return;
        if (!Ui.Confirm(this, L.Text("ConfirmClose"))) { _exit = false; return; }
        _closeWhenStopped = true;
        await _runner.StopAsync();
        Close();
    }
}
