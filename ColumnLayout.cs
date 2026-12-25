using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR COLUMN_LAYOUT: every table has movable columns that can be hidden with a right click on
// the header. Order, width and visibility are remembered.
public static class ColumnLayout
{
    private static AppSettings _settings = new();
    private static Action _save = () => { };

    public static bool Frozen { get; set; }

    public static void Use(AppSettings settings, Action save) => (_settings, _save) = (settings, save);

    public static readonly DependencyProperty IdProperty = DependencyProperty.RegisterAttached("Id", typeof(string), typeof(ColumnLayout));
    public static void SetId(DependencyObject column, string value) => column.SetValue(IdProperty, value);
    public static string? GetId(DependencyObject column) => (string?)column.GetValue(IdProperty);

    public static readonly DependencyProperty HintProperty = DependencyProperty.RegisterAttached("Hint", typeof(string), typeof(ColumnLayout));
    public static void SetHint(DependencyObject column, string value) => column.SetValue(HintProperty, value);
    public static string? GetHint(DependencyObject column) => (string?)column.GetValue(HintProperty);

    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached("Key", typeof(string), typeof(ColumnLayout),
        new PropertyMetadata(null, OnKey));
    public static void SetKey(DependencyObject grid, string value) => grid.SetValue(KeyProperty, value);
    public static string? GetKey(DependencyObject grid) => (string?)grid.GetValue(KeyProperty);

    private static void OnKey(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not DataGrid grid) return;
        bool applied = false;
        grid.Loaded += (_, _) =>
        {
            if (applied) return;
            applied = true;
            Apply(grid);
            if (Window.GetWindow(grid) is { } window) window.Closing += (_, _) => Capture(grid);
        };
        grid.ColumnReordered += (_, _) => Capture(grid);
        grid.PreviewMouseRightButtonUp += OnRightClick;
        grid.PreviewMouseMove += (_, args) =>
        {
            if (HeaderAt(args.OriginalSource) is { } header) Prepare(header);
        };
    }

    private static void Apply(DataGrid grid)
    {
        if (!_settings.Tables.TryGetValue(GetKey(grid)!, out var states)) return;
        var saved = states.OrderBy(s => s.Index)
            .Select(s => (State: s, Column: grid.Columns.FirstOrDefault(c => GetId(c) == s.Id)))
            .Where(x => x.Column is not null).ToList();
        foreach (var (state, column) in saved)
        {
            column!.Visibility = state.Visible ? Visibility.Visible : Visibility.Collapsed;
            if (state.Width is > 0) column.Width = new DataGridLength(state.Width.Value);
            column.DisplayIndex = Math.Clamp(state.Index, 0, grid.Columns.Count - 1);
        }
        foreach (var added in grid.Columns.Where(c => saved.All(x => x.Column != c)).ToList())
            added.DisplayIndex = grid.Columns.IndexOf(added);
    }

    private static void Capture(DataGrid grid)
    {
        if (Frozen) return;
        _settings.Tables[GetKey(grid)!] = grid.Columns.Where(c => GetId(c) is not null).Select(c => new ColumnState
        {
            Id = GetId(c)!,
            Index = c.DisplayIndex,
            Visible = c.Visibility == Visibility.Visible,
            Width = c.Width.IsAbsolute ? c.Width.Value : null,
        }).ToList();
        _save();
    }

    private static DataGridColumnHeader? HeaderAt(object source)
    {
        var node = source as DependencyObject;
        while (node is not null and not DataGridColumnHeader)
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        return (DataGridColumnHeader?)node;
    }

    // ANCHOR COLUMN_GRIPPER: the theme keeps the resize zones inside the header padding, which leaves the
    // separator line itself dead. Half of the zone belongs on each side of the line.
    internal static void Prepare(DataGridColumnHeader header)
    {
        foreach (string part in new[] { "PART_LeftHeaderGripper", "PART_RightHeaderGripper" })
            if (header.Template?.FindName(part, header) is Thumb gripper)
            {
                gripper.Width = 6;
                gripper.Margin = new Thickness(-header.Padding.Left, 0, -header.Padding.Right, 0);
            }
        if (header.Column is { } column && GetHint(column) is { } hint) header.ToolTip = hint;
    }

    // The header menu holds nothing but the columns; the row commands stay with the rows.
    private static void OnRightClick(object sender, MouseButtonEventArgs e)
    {
        var grid = (DataGrid)sender;
        var node = e.OriginalSource as DependencyObject;
        while (node is not null and not DataGridColumnHeader and not DataGridColumnHeadersPresenter)
            node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);
        if (node is null) return;
        e.Handled = true;

        ShowColumnMenu(grid);
    }

    private static void ShowColumnMenu(DataGrid grid)
    {
        var menu = new ContextMenu { PlacementTarget = grid };
        foreach (var column in grid.Columns.OrderBy(c => c.DisplayIndex))
        {
            var item = new MenuItem
            {
                Header = column.Header as string,
                IsCheckable = true,
                IsChecked = column.Visibility == Visibility.Visible,
                StaysOpenOnClick = true,
            };
            item.Click += (_, _) =>
            {
                // At least one column stays, otherwise there is no header left to click.
                if (!item.IsChecked && grid.Columns.Count(c => c.Visibility == Visibility.Visible) == 1) { item.IsChecked = true; return; }
                column.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed;
                Capture(grid);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
}
