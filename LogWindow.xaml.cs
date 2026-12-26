using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR LOG_VIEW: the HTML log of one run inside the app.
public partial class LogWindow : Window
{
    /// <summary>Finds a job and how to save it; set by the main window.</summary>
    public static Func<Guid, (JobDefinition Job, Action Save)?>? FindJob { get; set; }

    /// <summary>Storage and backup sets of a run; set by the main window.</summary>
    public static Func<RunRecord, (string Storage, IReadOnlyList<RunSet> Sets)>? FindSets { get; set; }

    private readonly Guid _jobId;
    private readonly List<(string Path, bool Locked)> _warnings;

    public LogWindow(RunRecord record, string html)
    {
        InitializeComponent();
        Ui.Prepare(this);
        Title = L.Text("LogTitle", record.JobName, L.Text(record.TypeKey), record.Started.ToString("g"));
        WindowPlacement.Track(this, "Log");
        _jobId = record.JobId;
        _warnings = HtmlLog.Warnings(html);
        if (_warnings.Count > 0 && FindJob?.Invoke(_jobId) is not null) IgnoreButton.Visibility = Visibility.Visible;
        if (record.Verify || record.Restore is not null) FilesTab.Visibility = Visibility.Collapsed;
        else ShowFiles(record);
        // Without this line the built-in browser renders like a very old one.
        Browser.NavigateToString(html.Replace("<!DOCTYPE html>", "<!DOCTYPE html>\n<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">"));
    }

    private void ShowFiles(RunRecord record)
    {
        if (FindSets?.Invoke(record) is not { } found) return;
        StorageText.Text = $"{L.Text("StorageLabel")} {found.Storage}";
        if (found.Sets.Count == 0) FileTree.Items.Add(new TreeViewItem { Header = L.Text("LogFilesGone") });
        foreach (var set in found.Sets)
        {
            var node = new TreeViewItem
            {
                Header = $"{L.Text("JobType" + set.Type)}  ·  {set.Started:g}  ·  {set.Folder}",
                IsExpanded = true,
                FontWeight = set.Current ? FontWeights.SemiBold : FontWeights.Normal,
            };
            foreach (var (name, size) in set.Zips) node.Items.Add(Leaf($"{name}  ·  {Ui.Size(size)}"));
            if (set.Copies > 0) node.Items.Add(Leaf(L.Text("LogFilesCopies", set.Copies, Ui.Size(set.CopyBytes))));
            FileTree.Items.Add(node);
        }

        static TreeViewItem Leaf(string text) => new() { Header = text, FontWeight = FontWeights.Normal };
    }

    private void OnIgnore(object sender, RoutedEventArgs e)
    {
        if (FindJob?.Invoke(_jobId) is not { } found) return;
        var open = _warnings.Where(w => !Selection.IsIgnored(found.Job, w.Path, false, w.Locked)).ToList();
        if (open.Count == 0) { Ui.Warn(this, L.Text("IgnoreAllDone")); return; }
        if (new IgnoreWindow(found.Job, open) { Owner = this }.ShowDialog() == true) found.Save();
    }

    // Only the log itself is shown.
    private void OnNavigating(object sender, NavigatingCancelEventArgs e) => e.Cancel = e.Uri is not null;
}
