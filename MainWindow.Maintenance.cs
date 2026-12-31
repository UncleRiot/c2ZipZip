using System.Diagnostics;
using Microsoft.Win32;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR MAINTENANCE: settings dialog, settings backup and restore.
public partial class MainWindow
{
    private void ShowSettings()
    {
        var dialog = new SettingsWindow(_settings, _folders, _runner.IsBusy, _rclone.Latest) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        L.Select(_settings.Language);
        ThemeManager.Apply(_settings.Design);
        _rclone.Enabled = _settings.ConnectRclone;
        _runner.Prune();
        ShowJobs(); // the overdue limit may have changed
        ShowHistory();
        ShowSets();
        try { _store.Save(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Warn(this, L.Text("SettingsSaveFailed", ex.Message));
        }
        ChangeFolders(dialog.NewFolders);
    }

    private void ChangeFolders(AppFolders next)
    {
        bool restart = !Same(next.Settings, _folders.Settings) || !Same(next.Catalog, _folders.Catalog) || !Same(next.Logs, _folders.Logs);
        if (!restart && Same(next.SettingsBackup, _folders.SettingsBackup) && Same(next.Backups, _folders.Backups) && Same(next.Staging, _folders.Staging)) return;
        try
        {
            if (restart) _folders.CopyTo(next);
            next.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Warn(this, L.Text("SettingsSaveFailed", ex.Message));
            return;
        }
        _folders.SettingsBackup = next.SettingsBackup;
        _folders.Backups = next.Backups;
        _folders.Staging = next.Staging;
        if (!restart) return;
        Ui.Warn(this, L.Text("RestartForFolders"));
        Restart();

        static bool Same(string a, string b) => AppFolders.Resolve(a).Equals(AppFolders.Resolve(b), StringComparison.OrdinalIgnoreCase);
    }

    private static string ArchiveName(string textKey) => $"c2ZipZip-{L.Text(textKey)}_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.zip";

    private void ExportSettings()
    {
        string folder = AppFolders.Resolve(_folders.SettingsBackup);
        try { Directory.CreateDirectory(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { folder = AppFolders.Root; }
        var dialog = new SaveFileDialog { InitialDirectory = folder, FileName = ArchiveName("ArchiveSettings"), Filter = "ZIP|*.zip", DefaultExt = "zip" };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            SaveData();
            _store.Save(_settings);
            SaveUploads();
            SettingsArchive.Export(dialog.FileName, _folders);
            Ui.Warn(this, L.Text("ExportDone", dialog.FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(this, L.Text("SaveFailed", ex.Message)); }
    }

    private void ImportSettings()
    {
        if (_runner.IsBusy) { Ui.Warn(this, L.Text("NotWhileRunning")); return; }
        var dialog = new OpenFileDialog { Filter = "ZIP|*.zip" };
        string folder = AppFolders.Resolve(_folders.SettingsBackup);
        if (Directory.Exists(folder)) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true || !Ui.Confirm(this, L.Text("ConfirmImport", dialog.FileName))) return;
        try
        {
            // The current state is kept, so a wrong choice can be undone.
            SettingsArchive.Export(Path.Combine(folder, ArchiveName("ArchiveBeforeRestore")), _folders);
            ColumnLayout.Frozen = true;
        _exit = true;
            SettingsArchive.Import(dialog.FileName, _folders);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ColumnLayout.Frozen = false;
            Ui.Warn(this, L.Text("ImportFailed", ex.Message));
            return;
        }
        Ui.Warn(this, L.Text("ImportDone"));
        Restart();
    }

    private void Restart()
    {
        // Nothing from memory may overwrite what is on disk now.
        ColumnLayout.Frozen = true;
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true });
        System.Windows.Application.Current.Shutdown();
    }
}
