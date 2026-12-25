using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR RULE_LIST: the rules as text, used for jobs and for profiles.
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
    }

    /// <summary>The list was edited here.</summary>
    public event Action? Changed;

    public void Bind(List<SelectionRule> rules)
    {
        _rules = rules;
        Show();
    }

    public void Show()
    {
        List.ItemsSource = _rules
            .OrderBy(r => Selection.IsPattern(r.Path)).ThenBy(r => r.Path, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => new ListBoxItem { Content = _pathsOnly ? r.Path : $"{L.Text("Rule" + r.Kind)}: {r.Path}", Tag = r })
            .ToList();
        OnSelected(this, null);
    }

    private List<SelectionRule> Selected => List.SelectedItems.Cast<ListBoxItem>().Select(i => (SelectionRule)i.Tag).ToList();

    private void OnSelected(object sender, SelectionChangedEventArgs? e)
    {
        EditButton.IsEnabled = List.SelectedItems.Count == 1;
        DeleteButton.IsEnabled = List.SelectedItems.Count > 0;
    }

    private void Done()
    {
        Show();
        Changed?.Invoke();
    }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var dialog = new RuleWindow(null, _rules, _pathsOnly) { Owner = Window.GetWindow(this) };
        if (dialog.ShowDialog() != true) return;
        Selection.Merge(_rules, dialog.Result);
        Done();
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
        Done();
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
