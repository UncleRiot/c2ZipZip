using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR RULE_LIST: the rules as text, used for jobs and for selection lists.
public partial class RuleList : UserControl
{
    private List<SelectionRule> _rules = [];

    private bool _pathsOnly;

    public RuleList() => InitializeComponent();

    /// <summary>A plain list of paths and patterns: nothing to include or exclude.</summary>
    public void PathsOnly()
    {
        _pathsOnly = true;
        Hint.Text = L.Text("PasteHintIgnore");
        ListButtons.Visibility = Visibility.Collapsed;
    }

    /// <summary>A selection list, not the selection of a job.</summary>
    public bool IsTemplate { get; set; }

    /// <summary>Suggested name of an exported file.</summary>
    public Func<string>? ExportName { get; set; }

    /// <summary>The list was edited here.</summary>
    public event Action? Changed;

    public void Bind(List<SelectionRule> rules)
    {
        _rules = rules;
        Show();
    }

    public void Show()
    {
        // Only what is shown can be marked, so deleting never touches hidden entries.
        string filter = FilterBox.Text.Trim();
        var shown = _rules
            .OrderBy(r => Selection.IsPattern(r.Path)).ThenBy(r => r.Path, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => new ListBoxItem { Content = _pathsOnly ? r.Path : $"{L.Text("Rule" + r.Kind)}: {r.Path}", Tag = r })
            .Where(i => ((string)i.Content).Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        List.ItemsSource = shown;
        Count.Text = filter.Length == 0 ? L.Text("EntryCount", _rules.Count) : L.Text("EntryCountFiltered", shown.Count, _rules.Count);
        ExportButton.IsEnabled = _rules.Count > 0;
        CondenseButton.IsEnabled = !_pathsOnly && Selection.Condense(_rules, IsTemplate) is var (_, found, unused) && found.Count + unused.Count > 0;
        OnSelected(this, null);
    }

    private void OnFilter(object sender, TextChangedEventArgs e) => Show();

    private List<SelectionRule> Selected => List.SelectedItems.Cast<ListBoxItem>().Select(i => (SelectionRule)i.Tag).ToList();

    private void OnSelected(object sender, SelectionChangedEventArgs? e)
    {
        EditButton.IsEnabled = List.SelectedItems.Count == 1;
        DeleteButton.IsEnabled = List.SelectedItems.Count > 0;
    }

    private void Done(bool added = false)
    {
        if (added) FilterBox.Clear(); // new entries must not be hidden
        Show();
        Changed?.Invoke();
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var dialog = new RuleWindow(null, _rules, _pathsOnly) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        Selection.Merge(_rules, dialog.Result);
        Done(added: true);
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        if (ProfileLibrary.Import(Window.GetWindow(this)!) is not { } file) return;
        int before = _rules.Count;
        Selection.Merge(_rules, file.Rules);
        if (_rules.Count == before) Ui.Warn(Window.GetWindow(this), L.Text("ImportNothingNew"));
        else Done(added: true);
    }

    private void OnExport(object sender, RoutedEventArgs e) => ProfileLibrary.Export(Window.GetWindow(this)!, ExportName?.Invoke() ?? "", _rules);

    // The patterns then count for all folders, so the user sees them first.
    private void OnCondense(object sender, RoutedEventArgs e)
    {
        var (rules, found, unused) = Selection.Condense(_rules, IsTemplate);
        var parts = new List<string>();
        if (found.Count > 0) parts.Add(L.Text("CondensePatterns", string.Join('\n', found.Select(f => L.Text("CondenseEntry", f.Pattern, f.Count)))));
        if (unused.Count > 0) parts.Add(L.Text("CondenseUnused", string.Join('\n', unused)));
        if (!Ui.Confirm(Window.GetWindow(this)!, L.Text("ConfirmCondense", _rules.Count, rules.Count, string.Join("\n\n", parts)))) return;
        _rules.Clear();
        _rules.AddRange(rules);
        Done(added: true);
    }

    private void OnEdit(object sender, RoutedEventArgs e)
    {
        if (Selected is not [var rule]) return;
        var dialog = new RuleWindow(rule, _rules, _pathsOnly) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        _rules.Remove(rule);
        _rules.AddRange(dialog.Result);
        Done();
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        var selected = Selected;
        if (selected.Count == 0) return;
        foreach (var rule in selected) _rules.Remove(rule);
        Done();
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (Selected.Count == 0) return;
        try { Clipboard.SetText(string.Join(Environment.NewLine, Selected.Select(r => r.Path))); }
        catch (ExternalException) { } // the clipboard is held by another program
    }

    // Pasted lines are exclusions; lines that are already there are skipped.
    private void OnPaste(object sender, RoutedEventArgs e)
    {
        string text;
        try { text = Clipboard.GetText(); }
        catch (ExternalException) { return; }
        Selection.TryParse(text, RuleKind.Exclude, out var rules);
        if (rules.Count == 0) return;
        Selection.Merge(_rules, rules);
        Done(added: true);
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete) OnDelete(sender, e);
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.V) OnPaste(sender, e);
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C) OnCopy(sender, e);
        else return;
        e.Handled = true;
    }
}
