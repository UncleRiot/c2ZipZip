using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class FolderWindow : Window
{
    private readonly StorageTarget _storage;
    private readonly string _catalogFolder;
    private readonly Guid _job;
    private readonly string _current;

    public FolderWindow(StorageTarget storage, string catalogFolder, Guid job, string current, string suggestion)
    {
        _storage = storage;
        _catalogFolder = catalogFolder;
        _job = job;
        _current = current;
        InitializeComponent();
        Ui.Prepare(this);
        NameBox.Text = suggestion;
        NameBox.Focus();
        NameBox.SelectAll();
    }

    private string NewName => NameBox.Text.Trim();

    private void OnNameChanged(object sender, TextChangedEventArgs e) =>
        PathText.Text = Path.Combine(_storage.Path, _current) + "\n→ " + _storage.Path.TrimEnd('\\') + '\\' + NewName;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (NewName.Equals(_current, StringComparison.Ordinal)) { DialogResult = false; return; }
        if (NewName.Length == 0 || NewName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || NewName.Trim('.', ' ') != NewName)
        {
            Ui.Warn(this, L.Text("ErrorFolderName"));
            return;
        }
        try { Relocate.RenameJobFolder(_catalogFolder, _storage, _job, NewName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Ui.Warn(this, ex.Message);
            return;
        }
        DialogResult = true;
    }
}
