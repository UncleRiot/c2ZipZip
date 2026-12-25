using System.Windows;
using System.Windows.Navigation;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR LOG_VIEW: the HTML log of one run inside the app.
public partial class LogWindow : Window
{
    /// <summary>Finds a job and how to save it; set by the main window.</summary>
    public static Func<Guid, (JobDefinition Job, Action Save)?>? FindJob { get; set; }

    private readonly Guid _jobId;
    private readonly List<(string Path, bool Locked)> _warnings;

    public LogWindow(RunRecord record, string html)
    {
        InitializeComponent();
        Ui.Prepare(this);
        Title = L.Text("LogTitle", record.JobName, L.Text("JobType" + record.Type), record.Started.ToString("g"));
        WindowPlacement.Track(this, "Log");
        _jobId = record.JobId;
        _warnings = HtmlLog.Warnings(html);
        if (_warnings.Count > 0 && FindJob?.Invoke(_jobId) is not null) IgnoreButton.Visibility = Visibility.Visible;
        // Without this line the built-in browser renders like a very old one.
        Browser.NavigateToString(html.Replace("<!DOCTYPE html>", "<!DOCTYPE html>\n<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">"));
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
