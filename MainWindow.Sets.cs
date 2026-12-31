using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR STORAGE_SETS: double click on a storage shows its backup sets.
public partial class MainWindow
{
    private Guid? _openStorage;

    private StorageTarget? OpenStorage => _data.Storages.FirstOrDefault(s => s.Id == _openStorage);
    private List<SetRow> SelectedSets => Sets.SelectedItems.OfType<SetRow>().ToList();

    private bool CanNote => OpenStorage is not null && SelectedSets.Count > 0 && SelectedSets.All(r => !_runner.IsActive(r.Set.JobId) && !_runner.IsReading(r.Set.JobId));
    private bool CanExpire => CanNote && !SelectedSets.Any(r => r.Set.Protected);
    private bool CanKeep(bool keep) => CanNote && SelectedSets.Any(r => r.Set.Kept != keep);
    private bool CanComment => CanNote && SelectedSets.Count == 1;
    private bool CanShowContents => OpenStorage is not null && SelectedSets.Count == 1;

    private List<BackupSet> ReadSets(Guid storage)
    {
        var running = new HashSet<Guid>(_data.Jobs.Where(j => _runner.IsRunning(j.Id)).Select(j => j.Id));
        return BackupSets.List(AppFolders.Resolve(_folders.Catalog), storage, _data.Jobs, running, keepNewest: _settings.KeepNewest);
    }

    private void OpenSets(StorageTarget? storage)
    {
        _openStorage = storage?.Id;
        ViewState.Set("OpenStorage", storage?.Id.ToString() ?? "");
        AllStorageView.Visibility = storage is null ? Visibility.Visible : Visibility.Collapsed;
        SetsView.Visibility = storage is null ? Visibility.Collapsed : Visibility.Visible;
        ShowSets();
    }

    private void ShowSets()
    {
        if (OpenStorage is not { } storage) { Sets.ItemsSource = null; RefreshCommands(); return; }
        var selected = SelectedSets.Select(r => (r.Set.JobId, r.Set.RunId)).ToHashSet();
        List<BackupSet> sets = [];
        try { sets = ReadSets(storage.Id); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { Ui.Warn(this, ex.Message); }
        var rows = sets.Select(s => new SetRow(s)).ToList();
        Sets.ItemsSource = rows;
        foreach (var row in rows.Where(r => selected.Contains((r.Set.JobId, r.Set.RunId)))) Sets.SelectedItems.Add(row);
        SetsTitle.Text = L.Text("SetsTitle", storage.Name);
        NoSetsHint.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshCommands();
    }

    private void ShowContents()
    {
        if (SelectedSets is not [var row]) return;
        try { new CatalogWindow(AppFolders.Resolve(_folders.Catalog), row) { Owner = this }.ShowDialog(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { Ui.Warn(this, ex.Message); }
    }

    private void KeepSets(bool keep)
    {
        if (OpenStorage is { } storage && CanKeep(keep)) Note(storage, SelectedSets, set => BackupSets.Note(AppFolders.Resolve(_folders.Catalog), storage, set, kept: keep));
    }

    private void CommentSet()
    {
        if (OpenStorage is not { } storage || !CanComment) return;
        var rows = SelectedSets;
        var dialog = new CommentWindow(rows[0].Set.Comment) { Owner = this };
        if (dialog.ShowDialog() == true) Note(storage, rows, set => BackupSets.Note(AppFolders.Resolve(_folders.Catalog), storage, set, comment: dialog.Comment));
    }

    private void Note(StorageTarget storage, List<SetRow> rows, Func<BackupSet, IReadOnlyList<RunMessage>> change)
    {
        try
        {
            var messages = rows.SelectMany(r => change(r.Set)).ToList();
            if (messages.Count > 0) Ui.Warn(this, string.Join('\n', messages.Select(m => m.Text)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { Ui.Warn(this, ex.Message); }
        ShowSets();
    }

    // ANCHOR MANUAL_EXPIRY: dependent sets are shown and the user decides; deleting is immediate.
    private void Expire()
    {
        if (OpenStorage is not { } storage || !CanExpire) return;
        List<BackupSet> all;
        try { all = ReadSets(storage.Id); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { Ui.Warn(this, ex.Message); return; }
        var remove = SelectedSets.Select(r => all.FirstOrDefault(s => s.JobId == r.Set.JobId && s.RunId == r.Set.RunId)).OfType<BackupSet>().ToList();
        var dependents = BackupSets.Dependents(remove, all);
        if (dependents.Count > 0)
        {
            var dialog = new ExpireWindow(remove, dependents) { Owner = this };
            if (dialog.ShowDialog() != true) return;
            if (dialog.IncludeDependents) remove = [.. remove, .. dependents];
        }
        string text = L.Text("ConfirmExpire", remove.Count, Ui.Size(remove.Sum(s => s.Size)));
        var losing = BackupSets.LosingLastFull(remove, all);
        if (losing.Count > 0) text = L.Text("WarnLastFull", string.Join(", ", losing)) + "\n\n" + text;
        var mirrors = remove.Where(s => s.Type == RunType.Mirror).Select(s => s.JobName).Distinct().ToList();
        if (mirrors.Count > 0) text = L.Text("WarnMirrorExpire", string.Join(", ", mirrors)) + "\n\n" + text;
        if (!Ui.Confirm(this, text)) return;

        Mouse.OverrideCursor = Cursors.Wait;
        IReadOnlyList<RunMessage> messages = [];
        try { messages = BackupSets.Delete(AppFolders.Resolve(_folders.Catalog), storage, remove, _settings.KeepNewest); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            messages = [new(MessageKind.Error, ex.Message)];
        }
        finally { Mouse.OverrideCursor = null; }
        if (messages.Count > 0) Ui.Warn(this, string.Join('\n', messages.Select(m => m.Text)));
        ShowStorages();
        ShowSets();
    }

    private void OnBackToStorages(object sender, RoutedEventArgs e) => OpenSets(null);
    private void OnSetSelected(object sender, SelectionChangedEventArgs e) => RefreshCommands();
    private void OnSetDoubleClick(object sender, MouseButtonEventArgs e) { if (OnRow(e)) ShowContents(); }

    private void OnSetsKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) Expire();
        else if (e.Key == Key.Enter) ShowContents();
        else return;
        e.Handled = true;
    }
}
