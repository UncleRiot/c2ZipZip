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

        List<SelectionRule> patterned = [Rule(@"D:\Data"), Rule(@"\Studio\", RuleKind.Exclude), Rule("*.tmp", RuleKind.Exclude)];
        Func<string, bool, bool> there = (path, _) => path == @"D:\Data\Studio";
        check(Selection.Shown(patterned, @"D:\Data", true, there) == NodeState.Partial, "a folder pattern makes the source partial");
        check(Selection.Shown(patterned, @"D:\Data\Studio", true, there) == NodeState.Excluded && Selection.ExcludedBy(patterned, @"D:\Data\Studio", true) == @"\Studio\", "the folder of a pattern is crossed out");
        check(Selection.Shown(patterned, @"D:\Data\a.tmp", false, there) == NodeState.Excluded && Selection.Shown(patterned, @"D:\Data\Other", true, there) == NodeState.Checked, "file patterns mark files only");
        check(Selection.Shown(patterned, @"D:\Data", true, (_, _) => false) == NodeState.Checked, "a pattern that hits nothing changes nothing");
        var shown = SelectionOverview.Build(patterned, there);
        check(shown is [{ State: NodeState.Partial, Children: [{ Name: "Studio", State: NodeState.Excluded }] }], "overview names what a pattern leaves out");

        List<SelectionRule> ticked = [Rule(@"D:\Data"), Rule(@"\Tool\App\", RuleKind.Exclude), Rule("*.tmp", RuleKind.Exclude)];
        string app = @"D:\Data\Tool\App";
        Selection.Cycle(ticked, app);
        check(Selection.Shown(ticked, app, true, (_, _) => false) == NodeState.Checked && Selection.IsIncluded(ticked, app + @"\Bin\a.exe"), "a tick beats the pattern");
        check(!Selection.IsIncluded(ticked, app + @"\a.tmp") && !Selection.IsIncluded(ticked, @"D:\Data\b.tmp"), "other patterns still count inside");
        check(Selection.Widened([Rule(@"D:\Data"), Rule(@"\Tool\App\", RuleKind.Exclude)], ticked), "a new exception needs a full backup");
        Selection.Cycle(ticked, app);
        check(ticked.Count == 3 && Selection.Shown(ticked, app, true, (_, _) => false) == NodeState.Excluded, "the next click takes the tick back");
        Selection.Cycle(ticked, app + @"\Bin");
        check(Selection.Shown(ticked, app, true, (_, _) => false) == NodeState.Partial && Selection.IsIncluded(ticked, app + @"\Bin\a.exe") && !Selection.IsIncluded(ticked, app + @"\x.exe"), "a tick inside a left out folder");

        List<SelectionRule> plain = [Rule(@"D:\Data"), Rule(@"D:\Data\Tool\App"), Rule(@"\Tool\App\", RuleKind.Exclude)];
        check(!Selection.IsIncluded(plain, app + @"\a.exe"), "a tick that was not set against a pattern does not beat it");
        check(Selection.FromText(Selection.ToText(ticked), out var again) is null && Selection.IsIncluded(again, app + @"\Bin\a.exe"), "the exception survives text");

        List<SelectionRule> settled = [Rule(@"D:\Data"), Rule(@"\Tool\App\", RuleKind.Exclude)];
        Selection.Cycle(settled, app);
        check(Selection.ExceptionFrom(settled, settled[^1]) == @"\Tool\App\", "an exception knows its pattern");
        Selection.RemovePattern(settled, @"\Tool\App\");
        check(settled is [{ Path: @"D:\Data" }], "without the pattern the exception goes too");

        var list = new SelectionProfile { Name = "Dev", Rules = [Rule(@"D:\Other"), Rule(@"\Tool\App\", RuleKind.Exclude)] };
        var linking = new JobDefinition { Rules = [Rule(@"D:\Data")], Lists = new() { Linked = [list.Id] } };
        linking.Resolve([list]);
        check(!JsonStore<JobDefinition>.Clone(linking).EffectiveRules.All(r => r.Kind == RuleKind.Include), "a copy of the job keeps the linked patterns");
        check(linking.EffectiveRules.Count == 2 && !Selection.IsIncluded(linking.EffectiveRules, app + @"\a.exe"), "a linked list adds its patterns, not its paths");
        Selection.Cycle(linking.Rules, app, shared: linking.Shared);
        check(linking.Rules is [_, { Forced: true }] && Selection.IsIncluded(linking.EffectiveRules, app + @"\a.exe"), "an exception from a linked pattern");
        Selection.Settle(linking.Rules, linking.Shared);
        check(linking.Rules.Count == 2, "the exception stays while the list has the pattern");
        linking.Lists.Off.Add(@"\tool\app\");
        linking.Resolve([list]);
        check(linking.Shared.Count == 0, "switched off for this job");

        var id = Guid.NewGuid();
        RunRecord written = new() { JobId = id, WrittenBytes = 5, Uploaded = false }, empty = new() { JobId = id, Uploaded = true };
        check(UploadCarrier.Of([written, empty, new() { JobId = Guid.NewGuid(), WrittenBytes = 1 }], id) == written, "a run without data does not confirm the job");
        check(UploadCarrier.Of([empty], id) is null, "nothing written yet");
    }
}