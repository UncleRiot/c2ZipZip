using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>Picks warnings of a log that the job shall not report again.</summary>
public partial class IgnoreWindow : Window
{
    private readonly JobDefinition _job;

    public IgnoreWindow(JobDefinition job, IReadOnlyList<(string Path, bool Locked)> warnings)
    {
        _job = job;
        InitializeComponent();
        WindowPlacement.Track(this, "Ignore");
        Ui.Prepare(this);
        Intro.Text = L.Text("IgnoreIntro", job.Name);
        List.ItemsSource = warnings.Select(w => w.Path).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        LockedBox.IsChecked = job.IgnoreLocked;
        if (!warnings.Any(w => w.Locked)) LockedBox.Visibility = Visibility.Collapsed;
        OnChanged(this, null);
    }

    private void OnChanged(object sender, RoutedEventArgs? e) =>
        ApplyButton.IsEnabled = List.SelectedItems.Count > 0 || (LockedBox.IsChecked == true) != _job.IgnoreLocked;

    private void OnSelectAll(object sender, RoutedEventArgs e) => List.SelectAll();

    private void OnApply(object sender, RoutedEventArgs e)
    {
        var paths = List.SelectedItems.Cast<string>();
        if (FoldersChoice.IsChecked == true) paths = paths.Select(p => System.IO.Path.GetDirectoryName(p) ?? p);
        Selection.Merge(_job.IgnoreRules, paths.Select(p => new SelectionRule { Path = p, Kind = RuleKind.Exclude }).ToList());
        _job.IgnoreLocked = LockedBox.IsChecked == true;
        DialogResult = true;
    }
}