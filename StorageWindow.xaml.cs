using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR STORAGE_PROPERTIES: editing a storage is one page; the wizard is only for new ones.
public partial class StorageWindow : Window
{
    private readonly StorageTarget _target;
    private readonly IReadOnlyList<StorageTarget> _others;
    private readonly string _catalogFolder;
    private readonly Action _saveNow;
    private readonly IReadOnlyList<JobDefinition> _jobs;
    private readonly string _separator;
    private readonly bool _busy;

    /// <param name="saveNow">A move happens at once, so its new path is stored even if the dialog is cancelled.</param>
    public StorageWindow(StorageTarget target, IReadOnlyList<StorageTarget> others, IReadOnlyList<JobDefinition> jobs, string separator,
        string catalogFolder, bool busy, Action saveNow)
    {
        _target = target;
        _others = others;
        _catalogFolder = catalogFolder;
        _saveNow = saveNow;
        _jobs = jobs;
        _separator = separator;
        _busy = busy;
        InitializeComponent();
        Ui.Prepare(this);

        foreach (var symbol in Enum.GetValues<StorageSymbol>())
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Image { Source = Images.Symbol(symbol), Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0) });
            row.Children.Add(new TextBlock { Text = L.Text("Storage" + symbol) });
            Symbols.Items.Add(new ComboBoxItem { Content = row });
        }
        Symbols.SelectedIndex = (int)target.ShownSymbol();
        NameBox.Text = target.Name;
        DescriptionBox.Text = target.Description;
        PathBox.Text = target.Path;
        ZipBox.Text = target.MaxZipGb.ToString(CultureInfo.CurrentCulture);
        MoveButton.IsEnabled = !busy;
        ShowFolders();
    }

    // ANCHOR JOB_FOLDERS: each job folder on this storage, to be moved under a new name.
    private void ShowFolders()
    {
        Folders.Children.Clear();
        bool online = StorageProbe.Check(_target).State == StorageState.Online;
        foreach (var job in online ? _jobs.OrderBy(j => j.Name, StringComparer.CurrentCultureIgnoreCase) : Enumerable.Empty<JobDefinition>())
        {
            string folder;
            try
            {
                var (name, exists) = Relocate.JobFolder(_catalogFolder, _target.Path, job, _separator);
                if (!exists) continue;
                folder = name;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { continue; }

            var button = new Button { Style = (Style)FindResource("DialogButton"), Content = L.Text("MoveButton"), IsEnabled = !_busy };
            button.Click += (_, _) =>
            {
                // A folder that already fits the job name keeps it as suggestion.
                string suggestion = Relocate.Differs(folder, job.Name, _separator) ? BackupEngine.JobFolderName(job.Name, _separator) : folder;
                if (new FolderWindow(_target, _catalogFolder, job.Id, folder, suggestion) { Owner = this }.ShowDialog() == true) ShowFolders();
            };
            string path = Path.Combine(_target.Path, folder);
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
            row.Children.Add(new TextBlock { Text = path, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) });
            Folders.Children.Add(row);
        }
        FolderSection.Visibility = Folders.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnMove(object sender, RoutedEventArgs e)
    {
        if (new MoveWindow(_target, _catalogFolder) { Owner = this }.ShowDialog() != true) return;
        PathBox.Text = _target.Path;
        _saveNow();
        ShowFolders();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        string name = NameBox.Text.Trim();
        if (name.Length == 0) { Ui.Warn(this, L.Text("ErrorNameMissing")); return; }
        if (_others.Any(s => s.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))) { Ui.Warn(this, L.Text("ErrorNameUsed")); return; }
        if (!double.TryParse(ZipBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double gb) || gb is < 0.1 or > 100)
        {
            Ui.Warn(this, L.Text("ErrorZipSize"));
            return;
        }
        _target.Symbol = (StorageSymbol)Math.Max(0, Symbols.SelectedIndex);
        _target.Name = name;
        _target.Description = DescriptionBox.Text.Trim();
        _target.MaxZipGb = gb;
        DialogResult = true;
    }
}
