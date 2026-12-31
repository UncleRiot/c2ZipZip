using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR JOB_ACTIVITY: live status of one job and its history.
public partial class ActivityWindow : Window
{
    private readonly JobRunner _runner;
    private readonly Guid _jobId;
    private readonly string _jobName;
    private readonly Dictionary<string, TextBlock> _values = [];
    private int _historyCount = -1;

    public ActivityWindow(JobRunner runner, Guid jobId, string jobName)
    {
        _runner = runner;
        _jobId = jobId;
        _jobName = jobName;
        InitializeComponent();
        WindowPlacement.Track(this, "Activity");
        Ui.Prepare(this);
        // ANCHOR ACTIVITY_DETAILS: the job, then what is read, then what is written; a little space between them.
        Fill(Details, "ActivityJobName", "ActivityType", "ActivityStatus", "ActivityOperation", "StorageLabel",
            "ActivityDirectory", "ActivityFile", "ActivityTarget", "ActivityTargetFile");
        foreach (string first in new[] { "ActivityDirectory", "ActivityTarget" }) ((Grid)_values[first].Parent).Margin = new Thickness(6, 12, 6, 2);
        Fill(Counts, "ActivityDirectories", "ActivityFiles", "ActivitySkipped", "ActivityErrors", "ActivityBytes", "ActivityKept");
        Fill(Times, "ActivityRate", "ActivityStart", "ActivityElapsed", "ActivityTotal", "ActivityRemaining");
        Refresh();
    }

    private void Fill(Panel panel, params string[] keys)
    {
        foreach (string key in keys)
        {
            var grid = new Grid { Margin = new Thickness(6, 2, 6, 2) };
            grid.ColumnDefinitions.Add(new() { Width = new GridLength(130) });
            grid.ColumnDefinitions.Add(new());
            grid.Children.Add(new TextBlock { Text = L.Text(key), FontWeight = FontWeights.SemiBold });
            var value = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(value, 1);
            grid.Children.Add(value);
            panel.Children.Add(grid);
            _values[key] = value;
        }
    }

    private void Set(string key, string text)
    {
        _values[key].Text = text;
        _values[key].ToolTip = text.Length == 0 ? null : text;
    }

    // What a restore measures, below source and target; hidden for backups.
    private void ShowDiagnosis(DiagnosisView? view)
    {
        string[] keys = ["ActivityStaging", "ActivityBottleneck", "ActivityIndicator"];
        if (view is null && !_values.ContainsKey(keys[0])) return;
        if (!_values.ContainsKey(keys[0]))
        {
            Fill(Details, keys);
            ((Grid)_values[keys[0]].Parent).Margin = new Thickness(6, 12, 6, 2);
        }
        foreach (string key in keys) ((Grid)_values[key].Parent).Visibility = view is null ? Visibility.Collapsed : Visibility.Visible;
        Set(keys[0], view?.Staging ?? "");
        Set(keys[1], view?.Bottleneck ?? "");
        Set(keys[2], view?.Indicator ?? "");
        _values[keys[1]].SetResourceReference(TextBlock.ForegroundProperty, view is { Advice: true } ? "WarningBrush" : "TextBrush");
    }

    /// <summary>Upload state of the storage; null hides the line.</summary>
    public void ShowSync(StorageSync? sync)
    {
        if (!_values.ContainsKey("ActivityUpload")) Fill(Details, "ActivityUpload");
        ((FrameworkElement)_values["ActivityUpload"].Parent).Visibility = sync is null ? Visibility.Collapsed : Visibility.Visible;
        Set("ActivityUpload", sync is null ? "" : Texts.Sync(sync));
    }

    public void Refresh()
    {
        var run = _runner.IsRunning(_jobId) ? _runner.Current : null;
        var record = run?.Record ?? _runner.Last(_jobId);
        var progress = run?.Context.Progress;
        CancelButton.IsEnabled = _runner.IsActive(_jobId);
        Header.Text = _jobName;

        Set("ActivityJobName", _jobName);
        Set("ActivityType", record is null ? "" : L.Text(record.TypeKey));
        Set("ActivityStatus", _runner.IsQueued(_jobId) ? L.Text("JobStateQueued") : record is null ? L.Text("JobStatusNever") : L.Text("Status" + record.Status));
        Set("ActivityOperation", progress?.Operation ?? "");
        Set("StorageLabel", record?.StorageName ?? "");
        string written = progress?.TargetFile ?? "";
        Set("ActivityDirectory", progress?.Directory ?? "");
        Set("ActivityFile", Path.GetFileName(progress?.File ?? ""));
        Set("ActivityTarget", written.Length > 0 ? Path.GetDirectoryName(written) ?? "" : progress?.Target ?? "");
        Set("ActivityTargetFile", written.Length > 0 && progress?.TargetMaxBytes is { } max
            ? L.Text(record?.Restore is null ? "ActivityZipSize" : "ActivityLoadSize", Path.GetFileName(written), Ui.Size(progress.TargetBytes), Ui.Size(max)) : Path.GetFileName(written));
        ShowDiagnosis(progress?.Diagnosis);
        Set("ActivityDirectories", progress?.Directories.ToString("N0") ?? "");
        Set("ActivityFiles", record?.Files.ToString("N0") ?? "");
        Set("ActivitySkipped", progress?.Skipped.ToString("N0") ?? "");
        Set("ActivityErrors", progress?.Errors.ToString("N0") ?? "");
        Set("ActivityBytes", record is null ? "" : Ui.Size(record.Bytes));
        // Only for a backup that continues a broken-off one.
        ((Grid)_values["ActivityKept"].Parent).Visibility = record is { KeptBytes: > 0 } ? Visibility.Visible : Visibility.Collapsed;
        Set("ActivityKept", Ui.Size(record?.KeptBytes ?? 0));
        Set("ActivityRate", record is { Rate: > 0 } ? Ui.Size((long)record.Rate) + "/s" : "");
        Set("ActivityStart", record?.Started.ToString("G") ?? "");
        Set("ActivityElapsed", record?.Elapsed.ToString(@"hh\:mm\:ss") ?? "");
        Set("ActivityTotal", record?.TotalBytes is { } total ? Ui.Size(total) : L.Text("NotAvailable"));
        Set("ActivityRemaining", run is not null && record?.Remaining is { } remaining ? remaining.ToString(@"hh\:mm\:ss") : L.Text("NotAvailable"));
        double? percent = record?.Percent;
        Progress.IsIndeterminate = run is not null && percent is null;
        Progress.Value = percent ?? 0;
        PercentText.Text = percent is { } value ? $"{value:0} %" : L.Text("NotAvailable");

        var history = _runner.History.Where(r => r.JobId == _jobId).ToList();
        if (history.Count != _historyCount)
        {
            _historyCount = history.Count;
            Runs.ItemsSource = history.Select(r => new HistoryRow(r)).Reverse().ToList();
        }
        else foreach (var row in Runs.Items.OfType<HistoryRow>()) row.Refresh();
    }

    private void OnCancelJob(object sender, RoutedEventArgs e)
    {
        if (Ui.Confirm(this, L.Text("ConfirmCancel", _jobName))) _runner.Cancel(_jobId);
    }

    private void OnRunDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Runs.SelectedItem is HistoryRow { StatusKey: not RunStatus.Running } row) MainWindow.OpenLog(this, row.Record, _runner.LogPath(row.Record));
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
