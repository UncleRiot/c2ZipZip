using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR OVERVIEW: the "Backup & Restore" view: a month with one colour per day, the runs of the chosen day, one-time jobs.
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
        if (DayStatus.Of(rows.Select(r => r.StatusKey)) is { } status)
            button.SetResourceReference(TagProperty, status switch { RunStatus.Success => "SuccessBrush", RunStatus.Failed => "ErrorBrush", _ => "WarningBrush" });
        string text = string.Join('\n', rows.GroupBy(r => r.Status).Select(g => $"{g.Key}: {g.Count()}"));
        if (text.Length > 0) button.ToolTip = text;
        AutomationProperties.SetName(button, date.ToString("D", Culture) + (text.Length > 0 ? ", " + text.Replace("\n", ", ") : ""));
        button.Checked += (_, _) => { _day = date; ShowDay(); };
        return button;
    }

    private void ShowDay()
    {
        var rows = _historyRows.Where(r => r.Started.Date == _day).ToList();
        FillHistory(DayRuns, rows);
        string date = _day.ToString("D", Culture);
        DayTitle.Text = rows.Count == 1 ? L.Text("DayTitleOne", date) : L.Text("DayTitle", date, rows.Count);
        NoDayHint.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RefreshCommands();
    }

    private static void FillHistory(HistoryGrid grid, List<HistoryRow> rows)
    {
        var selected = (grid.SelectedItem as HistoryRow)?.Record;
        // New rows would drop the sorting.
        var sorting = grid.Items.SortDescriptions.ToList();
        var arrows = grid.Columns.Select(c => c.SortDirection).ToList();
        grid.ItemsSource = rows;
        foreach (var sort in sorting) grid.Items.SortDescriptions.Add(sort);
        for (int i = 0; i < arrows.Count; i++) grid.Columns[i].SortDirection = arrows[i];
        grid.SelectedItem = rows.FirstOrDefault(r => r.Record == selected && r is not UploadHistoryRow);
    }

    // The ribbon acts on one row, so only one of the two lists has a selection.
    private void OnOverviewSelected(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count > 0)
        {
            _overviewGrid = (HistoryGrid)sender;
            (sender == DayRuns ? OneTimeJobs : DayRuns).SelectedItem = null;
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
