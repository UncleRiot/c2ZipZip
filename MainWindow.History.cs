using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR JOB_HISTORY: the history of one job in its own window, from a job line or from an entry below.
public partial class MainWindow
{
    private RibbonGroup[] _menuGroups = [];

    private void ShowJobHistory()
    {
        // The job line with everything that belongs to it, or one of its parts.
        var (name, wanted) = Jobs.SelectedItem switch
        {
            JobRow { Type: { } type } row => (row.Name, new Func<HistoryRow, bool>(h => h is not UploadHistoryRow && h.Record.JobId == row.Job.Id
                && h.Record.Type == type && !h.Record.Verify && h.Record.Restore is null)),
            JobRow row => (row.Job.Name, WholeJob(row.Job.Id)),
            VerifyRow row => (row.Name, h => h is not UploadHistoryRow && h.Record.JobId == row.Verify.Id),
            UploadRow row => (row.Name, h => h is UploadHistoryRow u && u.Task.JobId == row.Task.JobId),
            RestoreRow row => (row.Name, WholeJob(row.Restore.Id)),
            _ => ("", null),
        };
        if (wanted is not null) OpenJobHistory(name, wanted);
    }

    private void ShowEntryHistory()
    {
        if (SelectedHistory is not { } row) return;
        var id = row is UploadHistoryRow upload ? upload.Task.JobId : row.Record.JobId;
        // A verify job belongs to its backup job.
        if (row.Record.Verify && _data.Verifies.FirstOrDefault(v => v.Id == id) is { } verify) id = verify.JobId;
        string name = _data.Jobs.FirstOrDefault(j => j.Id == id)?.Name
            ?? (row is UploadHistoryRow u ? u.Task.JobName : row.Record.JobName);
        OpenJobHistory(name, WholeJob(id));
    }

    private Func<HistoryRow, bool> WholeJob(Guid jobId)
    {
        var ids = _data.Verifies.Where(v => v.JobId == jobId).Select(v => v.Id).Append(jobId).ToHashSet();
        return h => h is UploadHistoryRow upload ? upload.Task.JobId == jobId : ids.Contains(h.Record.JobId);
    }

    // ANCHOR HISTORY_COMMANDS: what a history entry offers, the same in every table of entries.
    private RibbonGroup[] HistoryGroups(Window owner, Func<List<HistoryRow>> selected, Action done) =>
    [
        new("GroupHistory", [new("CommandViewLog", "IconLog", () => ViewLog(owner, Only(selected())), () => IsFinished(Only(selected()))),
            new("CommandReconfigure", "IconEdit", () => Reconfigure(owner, Only(selected())), () => CanReconfigure(Only(selected()))),
            new("CommandDelete", "IconDelete", () => { DeleteHistory(owner, selected()); done(); }, () => selected().Any(IsFinished))]),
    ];

    private void OpenJobHistory(string name, Func<HistoryRow, bool> wanted)
    {
        var window = new HistoryWindow(name, _historyRows.Where(wanted).ToList(), OpenEntry) { Owner = this };
        void Reload()
        {
            ShowHistory();
            FillHistory(window.Entries, _historyRows.Where(wanted).ToList());
        }
        AttachHistoryMenu(window, window.Entries, Reload);
        window.Show();
    }

    // A table of entries in a window of its own: the same menu and keys as in the main window.
    private void AttachHistoryMenu(Window owner, DataGrid grid, Action done)
    {
        // The job history itself is greyed out: these tables already are one.
        RibbonGroup[] groups = [.. HistoryGroups(owner, () => Chosen(grid), done), new("", [new("CommandJobHistory", "IconLog")])];
        grid.ContextMenu = BuildContextMenu(groups);
        grid.SelectionChanged += (_, _) => { foreach (var command in groups.SelectMany(g => g.Commands)) command.Refresh(); };
        grid.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Delete) return;
            e.Handled = true;
            DeleteHistory(owner, Chosen(grid));
            done();
        };
    }

    private void OpenEntry(Window owner, HistoryRow row)
    {
        if (row.StatusKey == RunStatus.Running && !row.Record.Verify) ShowActivity(row.Record.JobId, row.Record.JobName);
        else OpenLog(owner, row.Record, _runner.LogPath(row.Record));
    }
}
