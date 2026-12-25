using C2ZipZip.Core;

static class OverviewChecks
{
    public static void Run(Action<bool, string> check)
    {
        SelectionRule Rule(string path, RuleKind kind = RuleKind.Include) => new() { Path = path, Kind = kind };
        var tree = SelectionOverview.Build(
        [
            Rule(@"C:\Program Files\tool"), Rule(@"C:\Users\x\Local\Outlook"), Rule(@"Z:\Profile\Desktop"),
            Rule(@"D:\"), Rule(@"D:\alt", RuleKind.Exclude), Rule("*.tmp", RuleKind.Exclude),
        ]);
        check(tree.Select(n => n.Name).SequenceEqual(["C:", "D:", @"Z:\Profile\Desktop"]), "overview drives, single chain on one line");
        check(tree[0].Children.Select(n => n.Name).SequenceEqual([@"Program Files\tool", @"Users\x\Local\Outlook"]), "overview branches");
        check(tree[0].State == NodeState.Partial && tree[0].Open && tree[2].State == NodeState.Checked, "overview states");
        check(tree[1].Children is [{ Name: "alt", State: NodeState.Excluded }] && !tree[1].Open, "exclusions stay folded");
        check(tree[2].Path == @"Z:\Profile\Desktop", "overview path");
    }
}