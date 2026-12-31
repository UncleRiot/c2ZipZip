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
    private ProfileLibrary? _library;
    private ListLinks? _links;

    private bool _pathsOnly;

    // A line of a linked list; Off: this job does not use it.
    private sealed record Linked(SelectionProfile List, SelectionRule Rule, bool Off);

    public RuleList()
    {
        InitializeComponent();
        List.ContextMenu.Opened += (_, _) => FillListMenu();
    }

    /// <summary>A plain list of paths and patterns: nothing to include or exclude.</summary>
    public void PathsOnly()
    {
        _pathsOnly = true;
        Hint.Text = L.Text("PasteHintIgnore");
        ListButtons.Visibility = Visibility.Collapsed;
        ToList.Visibility = Visibility.Collapsed;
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

    /// <summary>The selection lists; with links also the patterns that come from them.</summary>
    public void Use(ProfileLibrary library, ListLinks? links)
    {
        (_library, _links) = (library, links);
        ToList.Visibility = Visibility.Visible;
        Show();
    }

    private IReadOnlyList<SelectionRule> Effective =>
        _links is null ? _rules : [.. _rules, .. _links.Shared(_library!.Items, _rules)];

    public void Show()
    {
        // Only what is shown can be marked, so deleting never touches hidden entries.
        string filter = FilterBox.Text.Trim();
        var all = Effective;
        // An exception stands below the pattern it is one from, so the two do not look like a contradiction.
        var exceptions = _rules.Where(r => r.Forced)
            .Select(r => (Rule: r, Pattern: Selection.ExceptionFrom(all, r))).Where(e => e.Pattern is not null)
            .ToLookup(e => e.Pattern!, e => e.Rule, StringComparer.OrdinalIgnoreCase);
        var below = exceptions.SelectMany(g => g).ToHashSet();
        var lines = new List<(int Group, string Text, object Tag)>();

        void Add(int group, SelectionRule rule, string text, object tag)
        {
            lines.Add((group, text, tag));
            if (group != 2) return;
            foreach (var exception in exceptions[rule.Path].OrderBy(e => e.Path, StringComparer.CurrentCultureIgnoreCase))
                lines.Add((group, $"      ↳ {L.Text("RuleException")}: {exception.Path}", exception));
        }

        foreach (var rule in _rules.Except(below).OrderBy(r => Selection.IsPattern(r.Path)).ThenBy(r => r.Path, StringComparer.CurrentCultureIgnoreCase))
            Add(ListLinks.IsShared(rule) ? 2 : rule.Kind == RuleKind.Include ? 0 : 1, rule, _pathsOnly ? rule.Path : $"{L.Text("Rule" + rule.Kind)}: {rule.Path}", rule);
        if (_links is not null)
        {
            var used = _links.Shared(_library!.Items, _rules);
            foreach (var (list, rule) in _links.Patterns(_library.Items))
            {
                if (used.Contains(rule)) Add(2, rule, $"{L.Text("RuleExclude")} ({list.Name}): {rule.Path}", new Linked(list, rule, Off: false));
                else if (_links.IsOff(rule.Path)) lines.Add((2, $"{L.Text("RuleOff", list.Name)}: {rule.Path}", new Linked(list, rule, Off: true)));
            }
        }

        var shown = lines.Where(l => l.Text.Contains(filter, StringComparison.CurrentCultureIgnoreCase)).ToList();
        var items = new List<ListBoxItem>();
        string[] headers = ["GroupSources", "GroupExcludedPaths", "GroupPatterns"];
        for (int group = 0; group < 3; group++)
        {
            var members = shown.Where(l => _pathsOnly || l.Group == group).ToList();
            if (members.Count == 0) continue;
            if (!_pathsOnly) items.Add(new ListBoxItem { Content = new TextBlock { Text = L.Text(headers[group]), FontWeight = FontWeights.SemiBold }, IsEnabled = false });
            items.AddRange(members.Select(l => new ListBoxItem { Content = l.Text, Tag = l.Tag }));
            if (_pathsOnly) break;
        }
        List.ItemsSource = items;
        Count.Text = filter.Length == 0 ? L.Text("EntryCount", lines.Count) : L.Text("EntryCountFiltered", shown.Count, lines.Count);
        ExportButton.IsEnabled = _rules.Count > 0;
        CondenseButton.IsEnabled = !_pathsOnly && Selection.Condense(_rules, IsTemplate) is var (_, found, unused) && found.Count + unused.Count > 0;
        OnSelected(this, null);
    }

    private void OnFilter(object sender, TextChangedEventArgs e) => Show();

    private List<SelectionRule> Selected => List.SelectedItems.Cast<ListBoxItem>().Select(i => i.Tag).OfType<SelectionRule>().ToList();
    private List<Linked> SelectedLinked => List.SelectedItems.Cast<ListBoxItem>().Select(i => i.Tag).OfType<Linked>().ToList();

    private void OnSelected(object sender, SelectionChangedEventArgs? e)
    {
        EditButton.IsEnabled = List.SelectedItems.Count == 1 && Selected.Count == 1;
        DeleteButton.IsEnabled = Selected.Count + SelectedLinked.Count > 0;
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
        if (List.SelectedItems.Count != 1 || Selected is not [var rule]) return;
        var dialog = new RuleWindow(rule, _rules, _pathsOnly) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        _rules.Remove(rule);
        // An edited exception stays one as long as a pattern is in its way.
        foreach (var result in dialog.Result) result.Forced = rule.Forced && result.Kind == RuleKind.Include;
        _rules.AddRange(dialog.Result);
        Selection.Settle(_rules, Shared());
        Done();
    }

    private List<SelectionRule> Shared() => _links?.Shared(_library!.Items, _rules) ?? [];

    // A switched off line comes back with Delete; a used one asks where it goes.
    private void OnDelete(object sender, RoutedEventArgs e)
    {
        var selected = Selected;
        var linked = SelectedLinked;
        if (selected.Count + linked.Count == 0) return;
        foreach (var rule in selected) _rules.Remove(rule);
        foreach (var line in linked)
        {
            if (line.Off) _links!.Off.RemoveAll(p => p.Equals(line.Rule.Path, StringComparison.OrdinalIgnoreCase));
            else LinkedPatterns.Remove(Window.GetWindow(this)!, _library!, _links!, line.Rule.Path);
        }
        Selection.Settle(_rules, Shared());
        Done();
    }

    private void FillListMenu()
    {
        ToList.Items.Clear();
        var patterns = Selected.Where(ListLinks.IsShared).ToList();
        ToList.IsEnabled = patterns.Count > 0 && _library is { Items.Count: > 0 };
        if (!ToList.IsEnabled) return;
        foreach (var list in _library!.Items.OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            // As a text block, because a menu takes "_" in a plain text for an access key.
            var item = new MenuItem { Header = new TextBlock { Text = list.Name } };
            item.Click += (_, _) =>
            {
                Selection.Merge(list.Rules, patterns);
                _library.Save();
                // Linked, the job has it from the list from now on.
                if (_links?.Linked.Contains(list.Id) == true) _rules.RemoveAll(patterns.Contains);
                Done();
            };
            ToList.Items.Add(item);
        }
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        var paths = Selected.Concat(SelectedLinked.Select(l => l.Rule)).Select(r => r.Path).ToList();
        if (paths.Count == 0) return;
        try { Clipboard.SetText(string.Join(Environment.NewLine, paths)); }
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
