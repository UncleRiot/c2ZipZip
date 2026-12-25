using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class SettingsWindow : Window
{
    private static readonly string[] FolderKeys = ["FolderSettings", "FolderCatalog", "FolderLogs", "FolderSettingsBackup", "FolderBackups"];
    private readonly AppSettings _settings;
    private readonly TextBox[] _boxes = new TextBox[5];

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
        OverdueBox.Text = settings.OverdueDays.ToString();
        RcloneState.Text = !settings.ConnectRclone ? L.Text("RcloneHint") : rclone is null ? L.Text("RcloneSilent") : L.Text("RcloneConnected", rclone.App);
        FoldersHint.Text = L.Text(busy ? "FoldersBusy" : "FoldersHint");
        string[] values = [folders.Settings, folders.Catalog, folders.Logs, folders.SettingsBackup, folders.Backups];
        for (int i = 0; i < values.Length; i++) AddFolder(i, values[i], !busy);
        Ui.Prepare(this);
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
        string[] fallback = [defaults.Settings, defaults.Catalog, defaults.Logs, defaults.SettingsBackup, defaults.Backups];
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
        _settings.OverdueDays = days;
        _settings.FolderSeparator = separator;
        _settings.ConnectRclone = RcloneBox.IsChecked == true;
        NewFolders = new AppFolders { Settings = values[0], Catalog = values[1], Logs = values[2], SettingsBackup = values[3], Backups = values[4] };
        _settings.Language = (string)Languages.SelectedValue;
        _settings.Design = (string)Designs.SelectedValue;
        _settings.NameScheme = SchemeBox.Text.Trim() is { Length: > 0 } scheme ? scheme : BackupEngine.DefaultScheme;
        DialogResult = true;
    }
}
