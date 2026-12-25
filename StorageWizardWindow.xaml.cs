using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class StorageWizardWindow : Window
{
    private readonly StorageTarget _target;
    private readonly bool _isNew;
    private readonly IReadOnlyList<StorageTarget> _others;
    private int _page;

    private readonly string _defaultFolder;

    public StorageWizardWindow(StorageTarget target, bool isNew, IReadOnlyList<StorageTarget> others, string defaultFolder)
    {
        _target = target;
        _isNew = isNew;
        _defaultFolder = defaultFolder;
        _others = others;
        InitializeComponent();
        Ui.Prepare(this);

        foreach (var symbol in Enum.GetValues<StorageSymbol>()) Kinds.Items.Add(Entry(symbol));
        Kinds.SelectedIndex = (int)target.ShownSymbol();
        NameBox.Text = target.Name;
        DescriptionBox.Text = target.Description;
        PathBox.Text = isNew ? defaultFolder : target.Path;
        Drives.ItemsSource = DriveInfo.GetDrives().Select(d => d.Name).ToList();
        ZipBox.Text = target.MaxZipGb.ToString(CultureInfo.CurrentCulture);
        Show(0);
    }

    private StorageSymbol Symbol => (StorageSymbol)Math.Max(0, Kinds.SelectedIndex);

    private ListBoxItem Entry(StorageSymbol symbol)
    {
        var texts = new StackPanel { Width = 530 };
        texts.Children.Add(new TextBlock { Text = L.Text("Storage" + symbol), FontSize = 17 });
        texts.Children.Add(new TextBlock { Text = L.Text("Storage" + symbol + "Text"), TextWrapping = TextWrapping.Wrap });
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 8, 4, 8) };
        row.Children.Add(new Image { Source = Images.Symbol(symbol), Width = 32, Height = 32, Margin = new Thickness(0, 0, 14, 0) });
        row.Children.Add(texts);
        return new ListBoxItem { Content = row };
    }

    private void OnDrive(object sender, SelectionChangedEventArgs e)
    {
        if (Drives.SelectedItem is string drive) PathBox.Text = drive;
    }

    private void Show(int page)
    {
        _page = page;
        Question.Text = L.Text(page switch { 0 => "WizardType", 1 => "WizardName", _ => "WizardPath" });
        Kinds.Visibility = page == 0 ? Visibility.Visible : Visibility.Collapsed;
        NamePage.Visibility = page == 1 ? Visibility.Visible : Visibility.Collapsed;
        PathPage.Visibility = page == 2 ? Visibility.Visible : Visibility.Collapsed;
        BackButton.IsEnabled = page > 0;
        NextButton.Content = L.Text(page == 2 ? "Finish" : "Next");
        if (page == 1) NameBox.Focus();
    }

    private void OnBack(object sender, RoutedEventArgs e) => Show(_page - 1);

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (_page == 1)
        {
            string name = NameBox.Text.Trim();
            if (name.Length == 0) { Ui.Warn(this, L.Text("ErrorNameMissing")); return; }
            if (_others.Any(s => s.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))) { Ui.Warn(this, L.Text("ErrorNameUsed")); return; }
        }
        if (_page < 2) { Show(_page + 1); return; }
        Finish();
    }

    private void Finish()
    {
        string path = PathBox.Text.Trim();
        // The suggested folder is created on demand.
        if (path.Equals(_defaultFolder, StringComparison.OrdinalIgnoreCase))
        {
            try { Directory.CreateDirectory(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(this, L.Text("ErrorWrite", ex.Message)); return; }
        }
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path)) { Ui.Warn(this, L.Text("ErrorPathMissing")); return; }
        if (!double.TryParse(ZipBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out double gb) || gb is < 0.1 or > 100)
        {
            Ui.Warn(this, L.Text("ErrorZipSize"));
            return;
        }

        var draft = JsonStore<StorageTarget>.Clone(_target);
        draft.Path = Selection.Normalize(Path.GetFullPath(path));
        // A bare drive letter is shown with the free space of the drive.
        draft.Kind = draft.Path.Equals(Path.GetPathRoot(draft.Path), StringComparison.OrdinalIgnoreCase) ? StorageKind.Drive : StorageKind.Folder;
        try
        {
            if (!StorageProbe.Attach(draft, _isNew, _others.Select(s => s.Id).ToArray())) { Ui.Warn(this, L.Text("ErrorTargetInUse")); return; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Ui.Warn(this, L.Text("ErrorWrite", ex.Message));
            return;
        }

        _target.Id = draft.Id;
        _target.Kind = draft.Kind;
        _target.Symbol = Symbol;
        _target.Path = draft.Path;
        _target.Name = NameBox.Text.Trim();
        _target.Description = DescriptionBox.Text.Trim();
        _target.MaxZipGb = gb;
        DialogResult = true;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog();
        if (Directory.Exists(PathBox.Text)) dialog.InitialDirectory = PathBox.Text;
        if (dialog.ShowDialog(this) == true) PathBox.Text = dialog.FolderName;
    }
}
