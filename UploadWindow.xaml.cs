using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>Live view of one upload.</summary>
public partial class UploadWindow : Window
{
    private const int Shown = 200;
    private readonly UploadTask? _task;
    private readonly VerifyLive? _verify;
    private UploadEvent? _last;
    private int _pauses;

    public UploadWindow(UploadTask task)
    {
        _task = task;
        InitializeComponent();
        WindowPlacement.Track(this, "Upload");
        Ui.Prepare(this);
        Title = Header.Text = task.Name.Length > 0 ? task.Name : JobDefinition.AutoUploadName(task.JobName);
        Refresh();
    }

    // The same window for a running verify.
    public UploadWindow(string name, VerifyLive verify)
    {
        _verify = verify;
        InitializeComponent();
        Ui.Prepare(this);
        Title = Header.Text = name;
        OpenCaption.Text = L.Text("UploadOpenFiles");
        Refresh();
    }

    private void RefreshVerify(VerifyLive verify)
    {
        var lines = verify.Lines.ToList();
        bool done = verify.Items.Count > 0 && lines.Count >= verify.Items.Count;
        StateText.Text = L.Text(done ? "VerifyDone" : "GateVerifyRunning") + $" · {lines.Count:N0} / {verify.Items.Count:N0}";
        Progress.Value = verify.Percent;
        Amount.Text = $"{Ui.Size(lines.Sum(l => l.Line.Item.Size))} / {Ui.Size(verify.Items.Sum(i => i.Size))}";
        var checkedItems = lines.Select(l => l.Line.Item).ToHashSet();
        Open.ItemsSource = verify.Items.Where(i => !checkedItems.Contains(i)).Take(Shown)
            .Select(i => $"{i.Folder}\\{i.Name.Replace('/', '\\')}  ·  {Ui.Size(i.Size)}").ToList();
        Log.ItemsSource = Enumerable.Reverse(lines).Take(Shown).Select(l => Texts.Verify(l.At, l.Line)).ToList();
    }

    public void Refresh()
    {
        if (_verify is not null) { RefreshVerify(_verify); return; }
        if (_task is null) return;
        StateText.Text = _task.State is UploadState.Missing or UploadState.Done ? Texts.Upload(_task)
            : $"{Texts.Upload(_task)} · {L.Text("SyncOpen", _task.OpenFiles)}";
        Progress.Value = _task.Percent;
        Amount.Text = $"{Ui.Size(_task.DoneBytes)} / {Ui.Size(_task.TotalBytes)}";
        // Running and troubled files first; a very long queue is cut off.
        Open.ItemsSource = _task.Files.Where(f => !f.Finished)
            .OrderByDescending(f => f.Missing || f.Failed).ThenByDescending(f => f.Active).ThenByDescending(f => f.Verifying)
            .Take(Shown).Select(Line).ToList();
        int pauses = _task.Pauses.Sum(p => p.To is null ? 1 : 2);
        if (_task.Events.LastOrDefault() == _last && pauses == _pauses && Log.ItemsSource is not null) return;
        _pauses = pauses;
        _last = _task.Events.LastOrDefault();
        // Newest first; entries without a time stay at the end.
        var lines = _task.Events.Select(e => (e.At, Text: L.Text("UploadEvent" + e.Kind, _task.Short(e.Path))))
            .Concat(_task.PauseLines(Ui.Size).Select(p => (At: (DateTimeOffset?)p.At, p.Text)))
            .Reverse().OrderByDescending(e => e.At)
            .Select(e => $"{e.At?.LocalDateTime.ToString("T") ?? L.Text("UploadTimeUnknown")}  {e.Text}").ToList();
        Log.ItemsSource = lines;
    }

    private string Line(UploadFile file) => _task!.Short(file.Path) + "  ·  " + (
        file.Missing ? L.Text("UploadStateMissing") : file.Failed ? L.Text("UploadStateFailed")
        : file.Verifying ? L.Text("UploadStateVerifying") : file.Active ? $"{file.Percent ?? 0} %" : L.Text("UploadStateWaiting"))
        + "  ·  " + Ui.Size(file.Size);

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}