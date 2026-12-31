using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR MAIN_RESTORE: where restores are started from, those on hold, and setting one up again.
public partial class MainWindow
{
    private RestoreRow? SelectedRestore => SingleJobRow as RestoreRow;

    private bool CanRestore => StorageTab.IsChecked == true ? OpenStorage is not null || SelectedStorage is not null : _data.Storages.Count > 0;

    // The wizard opens with what is selected in the current view.
    private void NewRestore()
    {
        if (!CanRestore) return;
        OpenRestore(StorageTab.IsChecked == true
            ? OpenStorage is { } open ? new(Storage: open.Id, Set: SelectedSets is [var row] ? row.Set : null) : new(Storage: SelectedStorage!.Target.Id)
            : MonitorTab.IsChecked == true ? new(Job: SelectedJob?.Job.Id ?? SelectedVerify?.Verify.JobId) : new());
    }

    private void OpenRestore(RestoreStart start, RestoreJob? held = null, System.Windows.Window? owner = null)
    {
        var running = _data.Jobs.Where(j => _runner.IsRunning(j.Id)).Select(j => j.Id).ToHashSet();
        var used = _data.Restores.Select(r => r.Name).Concat(_runner.History.Where(r => r.Restore is not null).Select(r => r.JobName)).ToList();
        var dialog = new RestoreWindow(AppFolders.Resolve(_folders.Catalog), _data, running, start, held?.Name ?? RestoreJob.SuggestName(DateTime.Today, used), hold: held is not null) { Owner = owner ?? this };
        if (dialog.ShowDialog() != true) return;
        if (held is not null) _data.Restores.Remove(held);
        _data.Restores.Add(dialog.Job);
        SaveData();
        // The job monitor shows it waiting, running or on hold.
        MonitorTab.IsChecked = true;
        if (dialog.Hold) ShowJobs();
        else StartRestore(dialog.Job);
        Jobs.SelectedItem = Jobs.Items.OfType<RestoreRow>().FirstOrDefault(r => r.Restore == dialog.Job);
    }

    private void StartRestore(RestoreJob restore)
    {
        if (_data.Storages.FirstOrDefault(s => s.Id == restore.StorageId) is { } storage) _runner.Start(restore, storage, IsCloud(storage));
    }

    private void DeleteRestore(RestoreJob restore)
    {
        if (!Ui.Confirm(this, L.Text("ConfirmDeleteRestore", restore.Name))) return;
        _data.Restores.Remove(restore);
        SaveData();
        ShowJobs();
    }

    private static bool CanReconfigure(HistoryRow? row) => row is { StatusKey: not RunStatus.Running, Record.Restore: not null } and not UploadHistoryRow;

    private void Reconfigure(System.Windows.Window owner, HistoryRow? row)
    {
        if (CanReconfigure(row)) OpenRestore(new(Settings: row!.Record.Restore), owner: owner);
    }

    // A finished restore lives on in the history only; one that was still waiting stays when the program ends.
    private void DropFinishedRestores()
    {
        if (_data.Restores.RemoveAll(r => _runner.History.Any(h => h.JobId == r.Id && h.Status != RunStatus.Running)) > 0) SaveData();
    }
}
