using System.Windows;
using System.Windows.Controls;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>Adds any number of lines at once, or edits one rule.</summary>
public partial class RuleWindow : Window
{
    private readonly SelectionRule? _original;
    private readonly IReadOnlyList<SelectionRule> _rules;
    public List<SelectionRule> Result { get; private set; } = [];

    public RuleWindow(SelectionRule? original, IReadOnlyList<SelectionRule> rules, bool pathsOnly = false)
    {
        _original = original;
        _rules = rules;
        InitializeComponent();
        Ui.Prepare(this);
        // "Not selected" only results from clicking in the tree; it is offered if the rule already is one.
        var kinds = new List<RuleKind> { RuleKind.Include, RuleKind.Exclude };
        if (original?.Kind == RuleKind.Skip) kinds.Add(RuleKind.Skip);
        Kinds.ItemsSource = kinds.Select(k => new Choice(k.ToString(), L.Text("Rule" + k))).ToList();
        Kinds.SelectedValue = (original?.Kind ?? RuleKind.Exclude).ToString();
        if (original is null)
        {
            RuleText.AcceptsReturn = true;
            RuleText.Height = 220;
            RuleText.VerticalContentAlignment = VerticalAlignment.Top;
            RuleText.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }
        else RuleText.Text = original.Path;
        if (pathsOnly)
        {
            KindLabel.Visibility = Kinds.Visibility = Visibility.Collapsed;
            Hint.Text = L.Text("IgnoreHint");
        }
        RuleText.Focus();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var kind = Enum.Parse<RuleKind>((string)Kinds.SelectedValue);
        if (!Selection.TryParse(RuleText.Text, kind, out var parsed)) { Ui.Warn(this, L.Text("ErrorRulePattern")); return; }
        if (parsed.Count == 0) { Ui.Warn(this, L.Text("ErrorRulePath")); return; }
        if (_original is not null && _rules.Any(r => r != _original && r.Path.Equals(parsed[0].Path, StringComparison.OrdinalIgnoreCase)))
        {
            Ui.Warn(this, L.Text("ErrorRuleDuplicate"));
            return;
        }
        Result = parsed;
        DialogResult = true;
    }
}
