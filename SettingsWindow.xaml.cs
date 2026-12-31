using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class SettingsWindow : Window
{
    private static readonly string[] FolderKeys = ["FolderSettings", "FolderCatalog", "FolderLogs", "FolderSettingsBackup", "FolderBackups", "FolderStaging"];
    private readonly AppSettings _settings;
    private readonly TextBox[] _boxes = new TextBox[FolderKeys.Length];

    /// <summary>The folders as entered; valid after the dialog returned true.</summary>
    public AppFolders NewFolders { get; private set; }

    public SettingsWindow(AppSettings settings, AppFolders folders, bool busy, FeedMessage? rclone)
    {
        _settings = settings;
        NewFolders = folders;
        InitializeComponent();
        Languages.ItemsSource = L.Choices();
        Languages.SelectedValue = L.NormalizeSelection(settings.Language);
        Designs.ItemsSource = new Choice[] { new(AppSettings.Dark, L.Text("DesignDark")), new(AppSettings.Light, L.Text("DesignLight")) };
        Designs.SelectedValue = settings.Design == AppSettings.Light ? AppSettings.Light : AppSettings.Dark;
        SchemeBox.Text = settings.NameScheme;
        SeparatorBox.Text = settings.FolderSeparator;
        RcloneBox.IsChecked = settings.ConnectRclone;
        MinimizeTrayBox.IsChecked = settings.MinimizeToTray;
        CloseTrayBox.IsChecked = settings.CloseToTray;
        StorageWaitBox.Text = settings.StorageWaitMinutes.ToString();
        ContinueBox.IsChecked = settings.ContinueBackups;
        StagingBox.IsChecked = settings.Staging;
        StagingPercentBox.Text = settings.StagingPercent.ToString();
        OverdueBox.Text = settings.OverdueDays.ToString();
        LogDaysBox.Text = settings.LogDays.ToString();
        KeepNewestBox.IsChecked = settings.KeepNewest;
        RcloneState.Text = !settings.ConnectRclone ? L.Text("RcloneHint") : rclone is null ? L.Text("RcloneSilent") : L.Text("RcloneConnected", rclone.App);
        FoldersHint.Text = L.Text(busy ? "FoldersBusy" : "FoldersHint");
        string[] values = [folders.Settings, folders.Catalog, folders.Logs, folders.SettingsBackup, folders.Backups, folders.Staging];
        for (int i = 0; i < values.Length; i++) AddFolder(i, values[i], !busy);
        Categories.SelectedIndex = 0;
        Ui.Prepare(this);
    }

    private void OnCategory(object sender, SelectionChangedEventArgs e)
    {
        FrameworkElement[] pages = [GeneralPage, BackupPage, RestorePage, Folders, RclonePage];
        for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == Categories.SelectedIndex ? Visibility.Visible : Visibility.Hidden;
    }

    private void AddFolder(int index, string value, bool enabled)
    {
        var box = _boxes[index] = new TextBox { Text = value };
        var browse = new Button { Style = (Style)FindResource("DialogButton"), Content = L.Text("Browse") };
        browse.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog();
            string current = AppFolders.Resolve(box.Text.Trim());
            if (Directory.Exists(current)) dialog.InitialDirectory = current;
            if (dialog.ShowDialog(this) == true) box.Text = AppFolders.Shorten(dialog.FolderName);
        };
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3), IsEnabled = enabled };
        var label = new TextBlock { Text = L.Text(FolderKeys[index]), Width = 150, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        DockPanel.SetDock(label, Dock.Left);
        DockPanel.SetDock(browse, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(browse);
        row.Children.Add(box);
        Folders.Children.Add(row);
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var defaults = new AppFolders();
        string[] fallback = [defaults.Settings, defaults.Catalog, defaults.Logs, defaults.SettingsBackup, defaults.Backups, defaults.Staging];
        var values = new string[_boxes.Length];
        try
        {
            for (int i = 0; i < values.Length; i++)
                values[i] = _boxes[i].Text.Trim() is { Length: > 0 } text ? AppFolders.Shorten(text) : fallback[i];
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            Ui.Warn(this, ex.Message);
            return;
        }
        string separator = SeparatorBox.Text.Length == 0 ? BackupEngine.DefaultSeparator : SeparatorBox.Text;
        if (!BackupEngine.IsSeparator(separator)) { Ui.Warn(this, L.Text("ErrorSeparator")); return; }
        if (!int.TryParse(OverdueBox.Text.Trim(), out int days) || days < 0) { Ui.Warn(this, L.Text("ErrorOverdue")); return; }
        if (!int.TryParse(StagingPercentBox.Text.Trim(), out int percent) || percent is < 1 or > 100) { Ui.Warn(this, L.Text("ErrorStagingPercent")); return; }
        if (!int.TryParse(StorageWaitBox.Text.Trim(), out int wait) || wait is < 0 or > 1440) { Ui.Warn(this, L.Text("ErrorStorageWait")); return; }
        if (!int.TryParse(LogDaysBox.Text.Trim(), out int logDays) || logDays < 0) { Ui.Warn(this, L.Text("ErrorLogDays")); return; }
        _settings.LogDays = logDays;
        _settings.MinimizeToTray = MinimizeTrayBox.IsChecked == true;
        _settings.CloseToTray = CloseTrayBox.IsChecked == true;
        _settings.KeepNewest = KeepNewestBox.IsChecked == true;
        _settings.StorageWaitMinutes = wait;
        _settings.ContinueBackups = ContinueBox.IsChecked == true;
        _settings.OverdueDays = days;
        _settings.Staging = StagingBox.IsChecked == true;
        _settings.StagingPercent = percent;
        _settings.FolderSeparator = separator;
        _settings.ConnectRclone = RcloneBox.IsChecked == true;
        NewFolders = new AppFolders { Settings = values[0], Catalog = values[1], Logs = values[2], SettingsBackup = values[3], Backups = values[4], Staging = values[5] };
        _settings.Language = (string)Languages.SelectedValue;
        _settings.Design = (string)Designs.SelectedValue;
        _settings.NameScheme = SchemeBox.Text.Trim() is { Length: > 0 } scheme ? scheme : BackupEngine.DefaultScheme;
        DialogResult = true;
    }
}
