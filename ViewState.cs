using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR VIEW_STATE: the app comes back as it was left. Tabs and splitters take a ViewState.Key, other
// choices use Get and Set. Columns and sorting are COLUMN_LAYOUT, windows are WINDOW_PLACEMENT.
public static class ViewState
{
    private static AppSettings _settings = new();
    private static Action _save = () => { };

    public static void Use(AppSettings settings, Action save) => (_settings, _save) = (settings, save);

    public static string? Get(string key) => _settings.Views.GetValueOrDefault(key);

    public static void Set(string key, string value)
    {
        // After an import the file on disk counts.
        if (ColumnLayout.Frozen || Get(key) == value) return;
        _settings.Views[key] = value;
        _save();
    }

    public static readonly DependencyProperty KeyProperty = DependencyProperty.RegisterAttached("Key", typeof(string), typeof(ViewState),
        new PropertyMetadata(null, OnKey));
    public static void SetKey(DependencyObject element, string value) => element.SetValue(KeyProperty, value);
    public static string? GetKey(DependencyObject element) => (string?)element.GetValue(KeyProperty);

    private static void OnKey(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is TabControl tabs) Track(tabs);
        else if (target is GridSplitter splitter) Track(splitter);
    }

    private static void Track(TabControl tabs)
    {
        bool restored = false;
        tabs.Loaded += (_, _) =>
        {
            if (restored) return;
            if (int.TryParse(Get(GetKey(tabs)!), out int index) && index >= 0 && index < tabs.Items.Count
                && tabs.Items[index] is TabItem { Visibility: Visibility.Visible }) tabs.SelectedIndex = index;
            restored = true;
        };
        // The selection of lists inside the tabs bubbles up here as well.
        tabs.SelectionChanged += (_, args) =>
        {
            if (restored && args.OriginalSource == tabs) Set(GetKey(tabs)!, tabs.SelectedIndex.ToString(CultureInfo.InvariantCulture));
        };
    }

    // The sizes a splitter moves: the rows or columns of its grid, without those that size themselves.
    private static void Track(GridSplitter splitter)
    {
        bool restored = false;
        splitter.Loaded += (_, _) =>
        {
            if (restored) return;
            restored = true;
            if (splitter.Parent is not Grid grid || Get(GetKey(splitter)!) is not { } saved) return;
            var lengths = saved.Split(';');
            var parts = Lengths(grid, splitter);
            if (lengths.Length != parts.Count) return;
            var converter = new GridLengthConverter();
            for (int i = 0; i < parts.Count; i++)
                if (converter.ConvertFromInvariantString(lengths[i]) is GridLength length) parts[i].Write(length);
        };
        void Save()
        {
            if (splitter.Parent is Grid grid)
                Set(GetKey(splitter)!, string.Join(';', Lengths(grid, splitter).Select(p => new GridLengthConverter().ConvertToInvariantString(p.Read()))));
        }
        splitter.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => Save()));
        splitter.KeyUp += (_, _) => Save();
    }

    private static List<(Func<GridLength> Read, Action<GridLength> Write)> Lengths(Grid grid, GridSplitter splitter) =>
        (splitter.ResizeDirection == GridResizeDirection.Rows
            ? grid.RowDefinitions.Select(r => ((Func<GridLength>)(() => r.Height), (Action<GridLength>)(v => r.Height = v)))
            : grid.ColumnDefinitions.Select(c => ((Func<GridLength>)(() => c.Width), (Action<GridLength>)(v => c.Width = v))))
        .Where(p => !p.Item1().IsAuto).ToList();
}
