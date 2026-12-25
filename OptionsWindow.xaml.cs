using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class OptionsWindow : Window
{
    private readonly JobDefinition _job;
    private readonly List<SelectionRule> _ignore;

    public OptionsWindow(JobDefinition job, IReadOnlyList<StorageTarget> storages)
    {
        _job = job;
        InitializeComponent();
        Ui.Prepare(this);
        Storages.ItemsSource = storages;
        Storages.SelectedValue = job.StorageId;
        PreScanBox.IsChecked = job.PreScan;
        Show(job.Full, FullKeep, FullUnit, FullCompression);
        Show(job.Incremental, IncrementalKeep, IncrementalUnit, IncrementalCompression);
        IgnoreLockedBox.IsChecked = job.IgnoreLocked;
        _ignore = [.. job.IgnoreRules]; // a copy, so Cancel discards the changes
        IgnoreList.PathsOnly();
        IgnoreList.Bind(_ignore);
        Categories.SelectedIndex = 1;
    }

    private static void Show(Stage stage, TextBox keep, ComboBox unit, ComboBox compression)
    {
        keep.Text = stage.KeepFor.ToString();
        unit.ItemsSource = Enum.GetValues<KeepUnit>().Select(u => new Choice(u.ToString(), L.Text("Unit" + u))).ToList();
        unit.SelectedValue = stage.Unit.ToString();
        compression.ItemsSource = Enum.GetValues<Compression>().Select(c => new Choice(c.ToString(), L.Text("Compression" + c))).ToList();
        compression.SelectedValue = stage.Compression.ToString();
    }

    private void OnCategory(object sender, SelectionChangedEventArgs e)
    {
        var pages = new FrameworkElement[] { SchedulePage, StoragePage, VerifyPage, WarningPage };
        for (int i = 0; i < pages.Length; i++) pages[i].Visibility = i == Categories.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(FullKeep.Text, out int full) || full < 1 || !int.TryParse(IncrementalKeep.Text, out int incremental) || incremental < 1)
        {
            Categories.SelectedIndex = 1;
            Ui.Warn(this, L.Text("ErrorKeep"));
            return;
        }
        _job.StorageId = Storages.SelectedValue as Guid?;
        _job.PreScan = PreScanBox.IsChecked == true;
        Apply(_job.Full, full, FullUnit, FullCompression);
        Apply(_job.Incremental, incremental, IncrementalUnit, IncrementalCompression);
        _job.IgnoreLocked = IgnoreLockedBox.IsChecked == true;
        _job.IgnoreRules = _ignore;
        DialogResult = true;
    }

    private static void Apply(Stage stage, int keep, ComboBox unit, ComboBox compression)
    {
        stage.KeepFor = keep;
        stage.Unit = Enum.Parse<KeepUnit>((string)unit.SelectedValue);
        stage.Compression = Enum.Parse<Compression>((string)compression.SelectedValue);
    }
}
