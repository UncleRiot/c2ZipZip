using System.IO;
using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var store = new SettingsStore();
        AppSettings settings;
        string? damaged = null;
        try { settings = store.Load(out damaged); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(ex.Message, L.Text("AppName"), MessageBoxButton.OK, MessageBoxImage.Warning);
            settings = new AppSettings();
        }
        L.Select(settings.Language);
        ThemeManager.Apply(settings.Design);
        new MainWindow(store, settings).Show();
        if (damaged is not null)
            MessageBox.Show(MainWindow, L.Text("SettingsDamaged", damaged), L.Text("AppName"), MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
