using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>Live view of one upload.</summary>
public partial class UploadWindow : Window
{
    private const int Shown = 200;
    private readonly UploadTask _task;
    private UploadEvent? _last;

    public UploadWindow(UploadTask task)
    {
        _task = task;
        InitializeComponent();
        Ui.Prepare(this);
        Title = Header.Text = $"{task.JobName} – {L.Text("Upload")}";
        Refresh();
    }

    public void Refresh()
    {
        StateText.Text = _task.State is UploadState.Missing or UploadState.Done ? Texts.Upload(_task)
            : $"{Texts.Upload(_task)} · {L.Text("SyncOpen", _task.OpenFiles)}";
        Progress.Value = _task.Percent;
        Amount.Text = $"{Ui.Size(_task.DoneBytes)} / {Ui.Size(_task.TotalBytes)}";
        // Running and troubled files first; a very long queue is cut off.
        Open.ItemsSource = _task.Files.Where(f => !f.Finished)
            .OrderByDescending(f => f.Missing || f.Failed).ThenByDescending(f => f.Active).ThenByDescending(f => f.Verifying)
            .Take(Shown).Select(Line).ToList();
        if (_task.Events.LastOrDefault() == _last && Log.ItemsSource is not null) return;
        _last = _task.Events.LastOrDefault();
        var lines = _task.Events.AsEnumerable().Reverse()
            .Select(e => $"{e.At?.LocalDateTime.ToString("T") ?? L.Text("UploadTimeUnknown")}  {L.Text("UploadEvent" + e.Kind, _task.Short(e.Path))}").ToList();
        Log.ItemsSource = lines;
    }

    private string Line(UploadFile file) => _task.Short(file.Path) + "  ·  " + (
        file.Missing ? L.Text("UploadStateMissing") : file.Failed ? L.Text("UploadStateFailed")
        : file.Verifying ? L.Text("UploadStateVerifying") : file.Active ? $"{file.Percent ?? 0} %" : L.Text("UploadStateWaiting"))
        + "  ·  " + Ui.Size(file.Size);

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}