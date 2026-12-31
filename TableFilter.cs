using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace C2ZipZip;

// ANCHOR TABLE_FILTER: the one search of every table: a field at its top left that filters while typing.
public sealed class TableFilter : Grid
{
    public static readonly DependencyProperty TableProperty = DependencyProperty.Register(nameof(Table), typeof(DataGrid), typeof(TableFilter));
    public DataGrid? Table { get => (DataGrid?)GetValue(TableProperty); set => SetValue(TableProperty, value); }

    /// <summary>Rows with the same key stay together, e.g. a job and the lines below it.</summary>
    public Func<object, object>? Group { get; set; }

    private readonly TextBox _text = new() { Height = 26, MinHeight = 0, Padding = new Thickness(24, 3, 4, 3), VerticalContentAlignment = VerticalAlignment.Center };
    private DataGrid? _watched;

    public TableFilter()
    {
        Width = 200;
        _text.SetResourceReference(StyleProperty, "SearchBox");
        var icon = new Image { Width = 14, Height = 14, Margin = new Thickness(6, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
        icon.SetResourceReference(Image.SourceProperty, "IconSearch");
        var hint = new TextBlock { Margin = new Thickness(27, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextMutedBrush");
        hint.SetBinding(TextBlock.TextProperty, LocExtension.Create("TableFilter"));
        _text.SetBinding(System.Windows.Automation.AutomationProperties.NameProperty, LocExtension.Create("TableFilter"));
        Children.Add(_text);
        Children.Add(icon);
        Children.Add(hint);

        _text.TextChanged += (_, _) =>
        {
            hint.Visibility = _text.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
            Apply();
        };
        // Escape empties the field first and closes a dialog only when it is empty; Enter never presses its button.
        _text.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) e.Handled = true;
            else if (e.Key == Key.Escape && _text.Text.Length > 0) { _text.Clear(); e.Handled = true; }
        };
        Loaded += (_, _) => { Space(VisualTreeHelper.GetDpi(this)); Watch(Table); };
        Unloaded += (_, _) => Watch(null);
    }

    // Two screen pixels above and below the field, at every scaling.
    private void Space(DpiScale dpi) => _text.Margin = new Thickness(0, 2 / dpi.DpiScaleY, 0, 2 / dpi.DpiScaleY);

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Space(newDpi);
    }

    // New rows come without the filter, so it is put on again.
    private void Watch(DataGrid? grid)
    {
        var source = DependencyPropertyDescriptor.FromProperty(ItemsControl.ItemsSourceProperty, typeof(DataGrid));
        if (_watched is not null) source.RemoveValueChanged(_watched, OnRows);
        _watched = grid;
        if (grid is null) return;
        source.AddValueChanged(grid, OnRows);
        Apply();
    }

    private void OnRows(object? sender, EventArgs e) => Apply();

    private void Apply()
    {
        string text = _text.Text.Trim();
        if (Table is not { ItemsSource: { } rows } grid) return;
        if (text.Length == 0) { grid.Items.Filter = null; return; }

        var paths = grid.Columns.Where(c => c.Visibility == Visibility.Visible).Select(PathOf).OfType<string>().ToList();
        bool Matches(object row) => paths.Any(path => row.GetType().GetProperty(path)?.GetValue(row)?.ToString()?.Contains(text, StringComparison.CurrentCultureIgnoreCase) == true);
        if (Group is not { } key) { grid.Items.Filter = Matches; return; }
        var found = rows.Cast<object>().Where(Matches).Select(key).ToHashSet();
        grid.Items.Filter = row => found.Contains(key(row));
    }

    // What the cell shows: the named value, else the bound one, else the one sorted by.
    private static string? PathOf(DataGridColumn column) =>
        ColumnLayout.GetSearch(column) ?? ((column as DataGridBoundColumn)?.Binding as Binding)?.Path.Path ?? column.SortMemberPath;
}
