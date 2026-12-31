using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR MAIN_DATA: storages and jobs shown in the two views.
public partial class MainWindow
{
    private readonly HashSet<Guid> _expanded = [];

    // What acts on one row only finds none while several are selected, see MULTI_SELECT.
    private object? SingleJobRow => Jobs.SelectedItems.Count == 1 ? Jobs.SelectedItem : null;
    private JobRow? SelectedJob => SingleJobRow as JobRow;
    private ProfileLibrary Profiles => new(_data.Profiles, _data.Jobs, SaveData);

    private void ShowProfiles() => new ProfilesWindow(Profiles, pick: false) { Owner = this }.ShowDialog();
    private StorageRow? SelectedStorage => Storages.SelectedItems.Count == 1 ? Storages.SelectedItem as StorageRow : null;
    private List<StorageRow> SelectedStorages => Storages.SelectedItems.OfType<StorageRow>().ToList();

    private void ShowJobs()
    {
        var selected = Jobs.SelectedItems.Cast<object>().Select(RowKey).ToHashSet();
        var rows = new List<Row>();
        rows.AddRange(_data.Restores.Select(r => new RestoreRow(r, _data.Storages.FirstOrDefault(s => s.Id == r.StorageId), _runner)));
        foreach (var job in _data.Jobs.OrderBy(j => j.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var storage = _data.Storages.FirstOrDefault(s => s.Id == job.StorageId);
            bool expanded = _expanded.Contains(job.Id);
            // Missing files first, so a collapsed job does not hide them.
            var uploads = _uploads.Where(u => u.JobId == job.Id && !u.Complete).ToList();
            rows.Add(new JobRow(job, null, storage, expanded, _runner, _settings,
                uploads.FirstOrDefault(u => u.MissingFiles > 0) ?? uploads.LastOrDefault(), () => Gate(job.Id)));
            if (expanded) rows.AddRange((job.Mirror ? new[] { RunType.Mirror } : [RunType.Full, RunType.Incremental]).Select(t => new JobRow(job, t, storage, false, _runner, _settings)));
            if (expanded) rows.AddRange(_data.Verifies.Where(v => v.JobId == job.Id).Select(v => new VerifyRow(v, StateOf(v), storage, () => _live?.Verify == v ? _live : null)));
            if (expanded) rows.AddRange(uploads.Select(u => new UploadRow(u, storage, job.UploadTitle())));
        }
        ViewState.Set("ExpandedJobs", string.Join(',', _expanded.Where(id => _data.Jobs.Any(j => j.Id == id)).Order()));
        Jobs.ItemsSource = rows;
        foreach (var shown in rows.Where(r => selected.Contains(RowKey(r)))) Jobs.SelectedItems.Add(shown);
        ShowWeek();
        NoJobsHint.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        JobsTitle.Text = Ui.JobsTitle(_data.Jobs.Count + _data.Restores.Count);
        RefreshCommands();
    }

    // The same line after the list has been built anew.
    private static object RowKey(object row) => row switch
    {
        RestoreRow r => r.Restore,
        VerifyRow v => v.Verify,
        JobRow j => (j.Job.Id, j.Name),
        UploadRow u => u.Task,
        _ => row,
    };

    private void ShowStorages()
    {
        var selected = SelectedStorages.Select(r => r.Target.Id).ToHashSet();
        var rows = _data.Storages.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Select(s => new StorageRow(s, _runner)).ToList();
        Storages.ItemsSource = rows;
        foreach (var shown in rows.Where(r => selected.Contains(r.Target.Id))) Storages.SelectedItems.Add(shown);
        NoStorageHint.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshCommands();
        foreach (var row in rows) _ = CheckAsync(row);
    }

    // Network and cloud drives can answer slowly, so the window does not wait for them.
    private static async Task CheckAsync(StorageRow row) => row.Status = await Task.Run(() => StorageProbe.Check(row.Target));

    private void RefreshCommands()
    {
        if (_storageGroups is null) return; // while the window is being built
        foreach (var command in _jobGroups.Concat(_historyGroups).Concat(_storageGroups).Concat(_menuGroups).SelectMany(g => g.Commands)) command.Refresh();
    }

    private (JobDefinition, Action)? JobForLog(Guid id) =>
        _data.Jobs.FirstOrDefault(j => j.Id == id) is { } job ? (job, SaveData) : null;

    private (string, IReadOnlyList<RunSet>) SetsForLog(RunRecord record)
    {
        var storage = _data.Storages.FirstOrDefault(s => s.Id == record.StorageId);
        string name = storage is null ? record.StorageName : $"{storage.Name} ({storage.Path})";
        try { return (name, RunFiles.Chain(Path.Combine(AppFolders.Resolve(_folders.Catalog), record.JobId + ".db"), record.Started)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { Ui.Warn(this, ex.Message); return (name, []); }
    }

    private void SaveData()    {
        try { _dataStore.Save(_data); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(this, L.Text("SaveFailed", ex.Message)); }
    }

    private void NewJob()
    {
        if (_data.Storages.Count == 0) { Ui.Warn(this, L.Text("NeedStorage")); return; }
        int number = 1;
        while (_data.Jobs.Any(j => j.Name == L.Text("NewJobName", number.ToString("00000")))) number++;
        var job = new JobDefinition { Name = L.Text("NewJobName", number.ToString("00000")), StorageId = _data.Storages[0].Id };
        var dialog = new JobWindow(job, _data.Storages, _data.Jobs, Profiles, InfoFor(job), "", _data.Verifies) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _data.Jobs.Add(dialog.Job);
        ApplyVerify(dialog.Job.Id, dialog.VerifyName, dialog.VerifyFull, dialog.VerifyIncremental, dialog.VerifyDisk);
        _expanded.Add(dialog.Job.Id);
        SaveData();
        ShowJobs();
        OfferRclone([dialog.Job]);
    }

    private void EditJob()
    {
        if (SelectedRestore is { } restore) { OpenRestore(new(Settings: restore.Restore), restore.Restore); return; }
        if (SelectedVerify is { } check) { EditVerify(check.Verify); return; }
        if (SelectedJob is not { } row) return;
        var dialog = new JobWindow(row.Job, _data.Storages, _data.Jobs.Where(j => j != row.Job).ToList(), Profiles, InfoFor(row.Job), AutoVerify(row.Job.Id)?.Name, _data.Verifies) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        _data.Jobs[_data.Jobs.IndexOf(row.Job)] = dialog.Job;
        ApplyVerify(dialog.Job.Id, dialog.VerifyName, dialog.VerifyFull, dialog.VerifyIncremental, dialog.VerifyDisk);
        SaveData();
        ShowJobs();
        OfferRclone([dialog.Job]);
    }

    // Everything of the job is taken over; as a new job it starts its own folder and history.
    private void CopyJob()
    {
        if (SelectedJob is not { } row) return;
        var job = JsonStore<JobDefinition>.Clone(row.Job);
        job.Id = Guid.NewGuid();
        job.Name = L.Text("CopyName", row.Job.Name);
        for (int number = 2; _data.Jobs.Any(j => j.Name.Equals(job.Name, StringComparison.CurrentCultureIgnoreCase)); number++)
            job.Name = L.Text("CopyNameNumbered", row.Job.Name, number);
        var dialog = new JobWindow(job, _data.Storages, _data.Jobs, Profiles, InfoFor(job), AutoVerify(row.Job.Id) is null ? null : "", _data.Verifies) { Owner = this, VerifyDisk = AutoVerify(row.Job.Id)?.Disk ?? DiskCheck.Quick };
        if (dialog.ShowDialog() != true) return;
        _data.Jobs.Add(dialog.Job);
        ApplyVerify(dialog.Job.Id, dialog.VerifyName, dialog.VerifyFull, dialog.VerifyIncremental, dialog.VerifyDisk);
        SaveData();
        ShowJobs();
        OfferRclone([dialog.Job]);
    }

    private bool CanDelete => Jobs.SelectedItems.Count > 1 ? Deletable() is { Count: > 0 } : CanChange;

    // Of several rows everything that is not running right now.
    private List<(string Name, Action Delete)> Deletable()
    {
        var rows = Jobs.SelectedItems.Cast<object>().ToList();
        var list = new List<(string Name, Action Delete)>();
        foreach (var job in rows.OfType<JobRow>().Select(r => r.Job).Distinct().Where(j => !_runner.IsActive(j.Id)))
            list.Add((job.Name, () =>
            {
                _data.Jobs.Remove(job);
                foreach (var verify in _data.Verifies.Where(v => v.JobId == job.Id).ToList()) RemoveVerify(verify);
            }));
        foreach (var verify in rows.OfType<VerifyRow>().Select(r => r.Verify).Where(v => _live?.Verify != v))
            list.Add((verify.Name, () => RemoveVerify(verify)));
        foreach (var restore in rows.OfType<RestoreRow>().Select(r => r.Restore).Where(r => !_runner.IsActive(r.Id)))
            list.Add((restore.Name, () => _data.Restores.Remove(restore)));
        foreach (var upload in rows.OfType<UploadRow>().Where(u => !u.Task.Running))
            list.Add(($"{upload.Name} ({upload.Task.JobName})", () => DropUpload(upload.Task)));
        return list;
    }

    private void DeleteJobs()
    {
        var list = Deletable();
        if (list.Count == 0 || !Ui.Confirm(this, L.Text("ConfirmDeleteMany", string.Join('\n', list.Select(e => e.Name))))) return;
        foreach (var entry in list) entry.Delete();
        SaveData();
        SaveUploads();
        ShowJobs();
        ShowHistory();
    }

    private void DeleteJob()
    {
        if (Jobs.SelectedItems.Count > 1) { DeleteJobs(); return; }
        if (SelectedRestore is { } restore) { DeleteRestore(restore.Restore); return; }
        if (SelectedVerify is { } check) { DeleteVerify(check.Verify); return; }
        if (SelectedJob is not { } row || !Ui.Confirm(this, L.Text("ConfirmDeleteJob", row.Job.Name))) return;
        _data.Jobs.Remove(row.Job);
        foreach (var verify in _data.Verifies.Where(v => v.JobId == row.Job.Id).ToList()) RemoveVerify(verify);
        SaveData();
        ShowJobs();
    }

    private TargetInfo InfoFor(JobDefinition job) =>
        new(AppFolders.Resolve(_folders.Catalog), _settings.FolderSeparator, _settings.NameScheme, _runner.IsActive(job.Id) || _runner.IsReading(job.Id), IsCloud);

    private void AddStorage() => EditStorage(new StorageTarget(), isNew: true);

    private void EditSelectedStorage()
    {
        if (SelectedStorage is { } row) EditStorage(row.Target, isNew: false);
    }

    private void EditStorage(StorageTarget target, bool isNew)
    {
        var others = _data.Storages.Where(s => s != target).ToList();
        if (!isNew) new StorageWindow(target, others, _data.Jobs, _settings.FolderSeparator, AppFolders.Resolve(_folders.Catalog), _runner.IsBusy, SaveData) { Owner = this }.ShowDialog();
        else if (new StorageWizardWindow(target, isNew, others, AppFolders.Resolve(_folders.Backups)) { Owner = this }.ShowDialog() != true) return;
        if (isNew) _data.Storages.Add(target);
        SaveData();
        ShowStorages();
        ShowJobs();
        ShowHistory();
    }

    private async void InventoryStorage()
    {
        if (SelectedStorage is not { } row || !Ui.Confirm(this, L.Text("ConfirmInventory", row.Name))) return;
        string catalogs = AppFolders.Resolve(_folders.Catalog);
        var storages = _data.Storages.ToList();
        var jobs = _data.Jobs.ToList();
        // Nothing else may touch the catalogs meanwhile.
        IsEnabled = false;
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        string result;
        try { result = string.Join('\n', await Task.Run(() => Inventory.Run(catalogs, row.Target, storages, jobs, _settings.FolderSeparator))); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { result = ex.Message; }
        finally
        {
            IsEnabled = true;
            System.Windows.Input.Mouse.OverrideCursor = null;
        }
        Ui.Warn(this, result);
        ShowStorages();
    }

    private void RemoveStorage()
    {
        var chosen = SelectedStorages;
        if (chosen.Count == 0) return;
        var ids = chosen.Select(r => r.Target.Id).ToHashSet();
        var users = _data.Jobs.Where(j => j.StorageId is { } used && ids.Contains(used)).Select(j => j.Name)
            .Concat(_data.Restores.Where(r => r.StorageId is { } storage && ids.Contains(storage)).Select(r => r.Name)).ToList();
        if (users.Count > 0) { Ui.Warn(this, L.Text("StorageInUse", string.Join('\n', users))); return; }
        if (!Ui.Confirm(this, chosen.Count == 1 ? L.Text("ConfirmRemoveStorage", chosen[0].Name)
            : L.Text("ConfirmRemoveStorages", string.Join('\n', chosen.Select(r => r.Name))))) return;
        foreach (var row in chosen) _data.Storages.Remove(row.Target);
        SaveData();
        ShowStorages();
        ShowHistory();
    }

    private void OnExpand(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not JobRow { IsParent: true } row) return;
        if (!_expanded.Remove(row.Job.Id)) _expanded.Add(row.Job.Id);
        ShowJobs();
    }

    private void OnRowSelected(object sender, SelectionChangedEventArgs e) => RefreshCommands();

    private static bool OnRow(MouseButtonEventArgs e)
    {
        for (var node = e.OriginalSource as DependencyObject; node is not null; node = System.Windows.Media.VisualTreeHelper.GetParent(node))
            if (node is DataGridRow) return true;
            else if (node is System.Windows.Controls.Primitives.ButtonBase) return false;
        return false;
    }

    private void OnJobDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!OnRow(e)) return;
        if (Jobs.SelectedItem is UploadRow upload) { ShowUpload(upload.Task); return; }
        if (SelectedRestore is { } restore) { if (_runner.IsActive(restore.Restore.Id)) ShowActivity(restore.Restore.Id, restore.Name); else EditJob(); return; }
        if (SelectedVerify is { } check) { if (_live?.Verify == check.Verify) ShowVerify(); else EditVerify(check.Verify); return; }
        if (SelectedJob is not { } row) return;
        if (_runner.IsActive(row.Job.Id)) ShowActivity(row.Job.Id, row.Job.Name);
        else EditJob();
    }
    private void OnStorageDoubleClick(object sender, MouseButtonEventArgs e) { if (OnRow(e) && SelectedStorage is { } row) OpenSets(row.Target); }

    private void OnJobsKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && SingleJobRow is UploadRow upload) RemoveUpload(upload.Task);
        else if (e.Key == Key.Delete && CanDelete) DeleteJob();
        else if (e.Key == Key.Enter && Jobs.SelectedItem is UploadRow shown) { ShowUpload(shown.Task); e.Handled = true; }
    }
    private void OnStoragesKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) RemoveStorage();
        else if (e.Key == Key.Enter && SelectedStorage is { } row) { OpenSets(row.Target); e.Handled = true; }
    }

    // ANCHOR APP_MENU_TOGGLE: while the menu is open the button does not take clicks, so a second
    // click on it only closes the popup instead of opening it again.
    private void OnAppMenuClosed(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => AppMenuButton.IsHitTestVisible = true, System.Windows.Threading.DispatcherPriority.Input);

    private void OnAppMenu(object sender, RoutedEventArgs e)
    {
        MenuCommands.Children.Clear();
        AppMenu.IsOpen = !AppMenu.IsOpen;
        AppMenuButton.IsHitTestVisible = !AppMenu.IsOpen;
    }
}
