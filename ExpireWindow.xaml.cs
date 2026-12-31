using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

public partial class ExpireWindow : Window
{
    /// <summary>True: the dependent sets are deleted too; valid after the dialog returned true.</summary>
    public bool IncludeDependents { get; private set; }

    public ExpireWindow(IReadOnlyList<BackupSet> chosen, IReadOnlyList<BackupSet> dependents)
    {
        InitializeComponent();
        WindowPlacement.Track(this, "Expire");
        Ui.Prepare(this);
        Chosen.ItemsSource = chosen.Select(Line).ToList();
        Dependents.ItemsSource = dependents.OrderBy(s => s.Started).Select(Line).ToList();
    }

    private static string Line(BackupSet set) => $"{set.Started:g}   {set.JobName}   {L.Text("JobType" + set.Type)}   {Ui.Size(set.Size)}";

    private void OnAll(object sender, RoutedEventArgs e)
    {
        IncludeDependents = true;
        DialogResult = true;
    }

    private void OnSelectedOnly(object sender, RoutedEventArgs e) => DialogResult = true;
}
