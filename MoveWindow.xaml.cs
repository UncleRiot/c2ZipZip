using System.ComponentModel;
using System.Windows;
using Microsoft.Win32;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class MoveWindow : Window
{
    private readonly StorageTarget _target;
    private readonly string _catalogFolder;
    private CancellationTokenSource? _running;

    public MoveWindow(StorageTarget target, string catalogFolder)
    {
        _target = target;
        _catalogFolder = catalogFolder;
        InitializeComponent();
        Ui.Prepare(this);
        PathBox.Text = target.Path;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (Directory.Exists(PathBox.Text)) dialog.InitialDirectory = PathBox.Text;
        if (dialog.ShowDialog(this) == true) PathBox.Text = dialog.FolderName;
    }

    private async void OnOk(object sender, RoutedEventArgs e)
    {
        string path = PathBox.Text.Trim();
        if (!Path.IsPathFullyQualified(path)) { Ui.Warn(this, L.Text("ErrorPathMissing")); return; }
        try
        {
            if (PathOnly.IsChecked == true) Relocate.Repoint(_target, path);
            else
            {
                if (!Ui.Confirm(this, L.Text("ConfirmMove", _target.Path, path))) return;
                Input.IsEnabled = OkButton.IsEnabled = false;
                Working.Visibility = Visibility.Visible;
                var report = new Progress<(int Done, int Count, string Name)>(p =>
                {
                    WorkText.Text = L.Text("MoveProgress", p.Done, p.Count, p.Name);
                    Progress.Value = (double)p.Done / p.Count;
                });
                IProgress<(int, int, string)> sink = report;
                _running = new CancellationTokenSource();
                var token = _running.Token;
                var leftovers = await Task.Run(() => Relocate.Move(_target, path, _catalogFolder, (done, count, name) => sink.Report((done, count, name)), token));
                _running = null;
                if (leftovers.Count > 0) Ui.Warn(this, L.Text("MoveLeftovers", string.Join('\n', leftovers.Take(15))));
            }
            DialogResult = true;
        }
        catch (OperationCanceledException)
        {
            _running = null;
            Close();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or Microsoft.Data.Sqlite.SqliteException)
        {
            _running = null;
            Input.IsEnabled = OkButton.IsEnabled = true;
            Working.Visibility = Visibility.Collapsed;
            Ui.Warn(this, ex.Message);
        }
    }

    // While files move, closing only asks the work to stop; it cleans up and then closes.
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_running is { } running)
        {
            running.Cancel();
            e.Cancel = true;
        }
        base.OnClosing(e);
    }
}
