using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        AppFolders folders;
        try
        {
            folders = AppFolders.Load();
            folders.MoveOldFolders();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            // Starting with other folders would look like all jobs were lost.
            ThemeManager.Apply(AppSettings.Dark);
            Ui.Warn(null, ex.Message);
            Shutdown(1);
            return;
        }
        string settingsFolder = AppFolders.Resolve(folders.Settings);
        var store = new SettingsStore(settingsFolder);
        AppSettings settings;
        string? damaged = null;
        try { settings = store.Load(out damaged); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ThemeManager.Apply(AppSettings.Dark);
            Ui.Warn(null, ex.Message);
            settings = new AppSettings();
        }
        L.Select(settings.Language);
        ThemeManager.Apply(settings.Design);
        var dataStore = new DataStore(settingsFolder);
        BackupData data;
        string? damagedData;
        try { data = dataStore.Load(out damagedData); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Warn(null, ex.Message);
            Shutdown(1);
            return;
        }
        JobRunner runner;
        try { runner = new JobRunner(new HistoryStore(settingsFolder), settings, folders); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Warn(null, ex.Message);
            Shutdown(1);
            return;
        }
        Action saveLayout = () =>
        {
            try { store.Save(settings); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // only layout
        };
        ColumnLayout.Use(settings, saveLayout);
        WindowPlacement.Use(settings, saveLayout);
        MainWindow = new MainWindow(store, settings, folders, dataStore, data, runner);
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        MainWindow.Show();
        if (damagedData is not null) Ui.Warn(MainWindow, L.Text("DataDamaged", damagedData));
        if (damaged is not null)
            Ui.Warn(MainWindow, L.Text("SettingsDamaged", damaged));
    }
}
