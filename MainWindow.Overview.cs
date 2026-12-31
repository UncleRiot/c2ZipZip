using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR OVERVIEW: the "Backup & Restore" view: a month or the last 7, 14 or 30 days per job, the runs of the chosen day, one-time jobs.
public partial class MainWindow
{
    private DateTime _month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
    private DateTime _day = DateTime.Today;
    private List<HistoryRow> _historyRows = [];
    private HistoryGrid? _overviewGrid;

    // The texts follow the language of the app, the order of the days follows Windows.
    private static CultureInfo Culture => CultureInfo.GetCultureInfo(L.Language);

    private void ShowOverview()
    {
        FillHistory(OneTimeJobs, _historyRows.Where(r => r is not UploadHistoryRow && r.Record.Restore is not null).ToList());
        NoOneTimeHint.Visibility = OneTimeJobs.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowMonth();
        ShowDay();
        ShowWeek();
    }

    private void ShowMonth()
    {
        MonthTitle.Text = _month.ToString("MMMM yyyy", Culture);
        CalendarDays.Children.Clear();
        var first = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        for (int i = 0; i < 7; i++)
        {
            var name = new TextBlock { Text = Culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)(((int)first + i) % 7)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            name.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
            CalendarDays.Children.Add(name);
        }
        for (int i = ((int)_month.DayOfWeek - (int)first + 7) % 7; i > 0; i--) CalendarDays.Children.Add(new FrameworkElement());

        var days = _historyRows.ToLookup(r => r.Started.Date);
        for (var date = _month; date.Month == _month.Month; date = date.AddDays(1)) CalendarDays.Children.Add(DayButton(date, days[date].ToList()));
    }

    private RadioButton DayButton(DateTime date, List<HistoryRow> rows)
    {
        var button = new RadioButton
        {
            Style = (Style)FindResource("CalendarDay"),
            GroupName = "CalendarDay",
            Content = date.Day.ToString(),
            FontWeight = date == DateTime.Today ? FontWeights.Bold : FontWeights.Normal,
            IsChecked = date == _day,
            IsEnabled = date <= DateTime.Today || rows.Count > 0,
        };
        if (ToneOf(rows) is { } tone) button.SetResourceReference(TagProperty, tone);
        string text = Summary(rows);
        if (text.Length > 0) button.ToolTip = text;
        AutomationProperties.SetName(button, date.ToString("D", Culture) + (text.Length > 0 ? ", " + text.Replace("\n", ", ") : ""));
        button.Checked += (_, _) => { _day = date; _weekJob = null; ShowDay(); ShowWeek(); };
        return button;
    }

    private void ShowDay()
    {
        var job = _data.Jobs.FirstOrDefault(j => j.Id == _weekJob);
        var ofJob = job is null ? null : WholeJob(job.Id);
        var rows = _historyRows.Where(r => r.Started.Date == _day && (ofJob is null || ofJob(r))).ToList();
        FillHistory(DayRuns, rows);
        string date = _day.ToString("D", Culture);
        string title = rows.Count == 1 ? L.Text("DayTitleOne", date) : L.Text("DayTitle", date, rows.Count);
        DayTitle.Text = job is null ? title : $"{job.Name} · {title}";
        NoDayHint.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshCommands();
    }

    private Guid? _weekJob;
    private static readonly int[] WeekRanges = [7, 14, 30];
    private int _weekDays = WeekRanges.FirstOrDefault(d => d.ToString(CultureInfo.InvariantCulture) == ViewState.Get("WeekDays"), 7);

    // The header takes only the room its content asks for; stretched, the arrows reach its right edge.
    private void OnDaysHeaderLoaded(object sender, RoutedEventArgs e)
    {
        DependencyObject? node = (DependencyObject)sender;
        while (node is not null and not System.Windows.Controls.Primitives.DataGridColumnHeader) node = System.Windows.Media.VisualTreeHelper.GetParent(node);
        if (node is System.Windows.Controls.Primitives.DataGridColumnHeader header) header.HorizontalContentAlignment = HorizontalAlignment.Stretch;
    }

    // The left arrow goes one range back, the right one forward, both around.
    private void OnSwitchDays(object sender, RoutedEventArgs e)
    {
        int step = (string)((FrameworkElement)sender).Tag == "-1" ? -1 : 1;
        _weekDays = WeekRanges[(Array.IndexOf(WeekRanges, _weekDays) + step + WeekRanges.Length) % WeekRanges.Length];
        ViewState.Set("WeekDays", _weekDays.ToString(CultureInfo.InvariantCulture));
        ShowWeek();
    }

    // The colour and the words of a day, the same in the calendar and in the week view.
    private static string? ToneOf(IEnumerable<HistoryRow> rows) =>
        DayStatus.Of(rows.Select(r => r.StatusKey)) is not { } status ? null
            : status switch { RunStatus.Success => "SuccessBrush", RunStatus.Failed => "ErrorBrush", _ => "WarningBrush" };

    private static string Summary(IEnumerable<HistoryRow> rows) => string.Join('\n', rows.GroupBy(r => r.Status).Select(g => $"{g.Key}: {g.Count()}"));

    private void ShowWeek()
    {
        if (_weekJob is { } gone && _data.Jobs.All(j => j.Id != gone)) { _weekJob = null; ShowDay(); }
        DaysColumn.Header = L.Text(_weekDays switch { 7 => "ColumnLastDays", 14 => "ColumnLastWeeks", _ => "ColumnLastMonth" });
        // 30 days are bars that share whatever room there is; 7 and 14 are boxes of a fixed size.
        bool bars = _weekDays == 30;
        DaysColumn.MinWidth = bars ? 150 : 20;
        DaysColumn.Width = bars ? new DataGridLength(1, DataGridLengthUnitType.Star) : new DataGridLength(150);
        Week.HorizontalAlignment = bars ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
        var selected = Week.SelectedItems.OfType<WeekRow>().Select(r => r.Job.Id).ToHashSet();
        var rows = _data.Jobs.OrderBy(j => j.Name, StringComparer.CurrentCultureIgnoreCase).Select(job =>
        {
            var runs = _historyRows.Where(WholeJob(job.Id)).ToLookup(r => r.Started.Date);
            // The oldest day left, today right.
            return new WeekRow(job, Enumerable.Range(1 - _weekDays, _weekDays).Select(offset => DateTime.Today.AddDays(offset)).Select(date =>
            {
                string summary = Summary(runs[date]), tip = date.ToString("D", Culture);
                return new WeekDay(job.Id, date, ToneOf(runs[date]), summary.Length > 0 ? tip + "\n" + summary : tip, date == DateTime.Today, _weekJob == job.Id && date == _day, _weekDays == 14, bars, date.DayOfWeek == CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek);
            }).ToList());
        }).ToList();
        Fill(Week, rows);
        foreach (var row in rows.Where(r => selected.Contains(r.Job.Id))) Week.SelectedItems.Add(row);
    }

    private void OnWeekDay(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).DataContext is not WeekDay day) return;
        (_weekJob, _day, _month) = (day.JobId, day.Date, new(day.Date.Year, day.Date.Month, 1));
        ShowMonth();
        ShowDay();
        ShowWeek();
    }

    // Back at the calendar the day shows all jobs again.
    private void OnOverviewTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != OverviewTabs || !IsInitialized || _storageGroups is null) return;
        if (CalendarTab.IsSelected && _weekJob is not null) { _weekJob = null; ShowDay(); }
        ShowWeek();
    }

    private void ShowWeekHistory()
    {
        if (Week.SelectedItems is [WeekRow row]) OpenJobHistory(row.Name, WholeJob(row.Job.Id));
    }

    private void OnWeekDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) { if (OnRow(e)) ShowWeekHistory(); }

    private void OnWeekKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter || e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase) return;
        e.Handled = true;
        ShowWeekHistory();
    }

    // New rows would drop the sorting.
    private static void Fill(DataGrid grid, System.Collections.IEnumerable rows)
    {
        var sorting = grid.Items.SortDescriptions.ToList();
        var arrows = grid.Columns.Select(c => c.SortDirection).ToList();
        grid.ItemsSource = rows;
        // A saved sorting is already back, see COLUMN_LAYOUT.
        if (grid.Items.SortDescriptions.Count == 0) foreach (var sort in sorting) grid.Items.SortDescriptions.Add(sort);
        for (int i = 0; i < arrows.Count; i++) grid.Columns[i].SortDirection = arrows[i];
    }

    private static void FillHistory(HistoryGrid grid, List<HistoryRow> rows)
    {
        var selected = grid.SelectedItems.OfType<HistoryRow>().Select(EntryKey).ToHashSet();
        Fill(grid, rows);
        foreach (var row in rows.Where(r => selected.Contains(EntryKey(r)))) grid.SelectedItems.Add(row);
    }

    // An upload entry may share its run with the entry of the backup.
    private static object EntryKey(HistoryRow row) => row is UploadHistoryRow upload ? upload.Task : row.Record;

    // The ribbon acts on one row, so only one of the two lists has a selection.
    private void OnOverviewSelected(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0)
        {
            _overviewGrid = (HistoryGrid)sender;
            (sender == DayRuns ? OneTimeJobs : DayRuns).UnselectAll();
        }
        RefreshCommands();
    }

    private void OnPreviousMonth(object sender, RoutedEventArgs e) { _month = _month.AddMonths(-1); ShowMonth(); }
    private void OnNextMonth(object sender, RoutedEventArgs e) { _month = _month.AddMonths(1); ShowMonth(); }

    private void OnToday(object sender, RoutedEventArgs e)
    {
        _day = DateTime.Today;
        _month = new(_day.Year, _day.Month, 1);
        ShowMonth();
        ShowDay();
    }
}
