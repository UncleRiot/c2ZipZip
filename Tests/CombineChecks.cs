using C2ZipZip.Core;

// Several selection lists in one job back up what the lists back up on their own.
static class CombineChecks
{
    public static void Run(Action<bool, string> check)
    {
        static string Text(IEnumerable<SelectionRule> rules) => string.Join(" ", rules.Select(r => r.Kind.ToString()[0] + ":" + r.Path));

        List<SelectionRule> documents = [In(@"C:\Docs"), Out("*.tmp"), Out(@"*\bin\"), Out(@"C:\Docs\Old")], photos = [In(@"D:\Photos"), Out(".git")];
        var job = new List<SelectionRule>();
        check(Selection.Combine(job, [documents, photos]).SequenceEqual(["*.tmp", @"*\bin\", ".git"]), "patterns that reach other lists are reported");
        check(job.Count == documents.Count + photos.Count, "every entry is taken over once: " + Text(job));
        check(!Selection.IsIncluded(job, @"C:\Docs\a\x.tmp") && !Selection.IsIncluded(job, @"D:\Photos\x.tmp"), "a pattern counts for the job: " + Text(job));
        check(!Selection.IsIncluded(job, @"C:\Docs\Old\x") && Selection.IsIncluded(job, @"D:\Photos\Old\x"), "a full path only counts there");
        int count = job.Count;
        Selection.Combine(job, [documents]);
        check(job.Count == count, "adding a list again changes nothing: " + Text(job));

        var one = new List<SelectionRule>();
        Selection.Combine(one, [documents]);
        check(Text(one) == Text(documents), "one list is copied as it is");
        var general = new List<SelectionRule>();
        Selection.Combine(general, [documents, photos, [Out("*.bak")]]);
        check(general.Any(r => r.Path == "*.bak") && !Selection.IsIncluded(general, @"D:\Photos\x.bak"), "a list without folders counts for the job");
        var open = new List<SelectionRule>();
        Selection.Combine(open, [documents, [In(@"C:\Docs\Old")]]);
        check(Selection.IsIncluded(open, @"C:\Docs\Old\x"), "selected in one list beats left out in another");
        check(Selection.Combine([], [documents, [In(@"C:\Docs\New")]]).Contains("*.tmp"), "overlapping exclusions are reported");

        // Random lists: without a report the result is exact; with one it never selects more than the lists do.
        var random = new Random(4);
        string[] folders = [@"C:\", @"C:\a", @"C:\a\b", @"C:\ab", @"D:\", @"D:\a", @"D:\bin", @"D:\bin\a"];
        string[] patterns = ["*.tmp", "bin", "~$*", "*a*", @"*\bin\", @"\a\", @"\b\x.tmp", "a?c", "a*c", @"D:\*\x.tmp", @"abc\"];
        string[] files = (from f in folders from s in new[] { "", @"\a", @"\b", @"\bin", @"\bin\a", @"\abc" } from n in new[] { "x.tmp", "x.txt", "bin", "~$q", "abc", "axc" } select f.TrimEnd('\\') + s + '\\' + n).Distinct().ToArray();
        int exact = 0;
        for (int round = 0; round < 1500; round++)
        {
            List<SelectionRule> List()
            {
                var rules = new List<SelectionRule>();
                for (int i = random.Next(1, 4); i > 0; i--) Selection.Merge(rules, [new() { Path = folders[random.Next(folders.Length)], Kind = i == 1 ? RuleKind.Include : (RuleKind)random.Next(3) }]);
                for (int i = random.Next(0, 3); i > 0; i--) Selection.Merge(rules, [Out(patterns[random.Next(patterns.Length)])]);
                return rules;
            }
            var lists = new[] { List(), List(), List() }.Where(l => Selection.Sources(l).Count > 0).ToList();
            var result = new List<SelectionRule>();
            bool clean = Selection.Combine(result, lists).Count == 0;
            if (clean) exact++;
            string? wrong = files.FirstOrDefault(f => (Selection.IsIncluded(result, f), lists.Any(l => Selection.IsIncluded(l, f))) is var (now, any) && now != any && (clean || now));
            check(wrong is null, $"combined lists: {wrong} | {string.Join(" + ", lists.Select(Text))} = {Text(result)}");
            if (wrong is not null) return;
        }
        check(exact > 80, "enough exact cases: " + exact);
        Condensing(check);
        TextFile(check);
    }

    private static SelectionRule In(string path) => new() { Path = path, Kind = RuleKind.Include };
    private static SelectionRule Out(string path) => new() { Path = path, Kind = RuleKind.Exclude };

    private static void Condensing(Action<bool, string> check)
    {
        // What 0.4.43 to 0.4.55 made of two lists.
        string[] folders = [@"C:\a", @"C:\b\c", @"D:"], names = [@"bin\", @".vs\", "Thumbs.db", @"x\cache\", @"foo*\"];
        var rules = folders.Select(f => In(f.Length == 2 ? f + '\\' : f)).ToList();
        foreach (string f in folders) rules.AddRange([.. names.SelectMany(n => new[] { Out($@"{f}\{n}"), Out($@"{f}\*\{n}") }), Out(f + @"\*.tmp")]);
        rules.AddRange([Out(@"C:\a\own"), Out(@"C:\a\*\once\"), Out("*.bak"), new() { Path = @"C:\a\skip", Kind = RuleKind.Skip }]);
        var before = rules.ToList();
        var (after, found, _) = Selection.Condense(rules);
        check(found.Count == 6 && found.Where(f => f.Pattern != "*.tmp").All(f => f.Count == 6) && found.Single(f => f.Pattern == "*.tmp").Count == 3, "all patterns are found: " + string.Join(", ", found));
        check(after.Count == 3 + 6 + 4 && after.Any(r => r.Path == @"C:\a\own") && after.Any(r => r.Path == @"C:\a\*\once\") && after.Any(r => r.Kind == RuleKind.Skip), "own entries stay: " + string.Join(" ", after.Select(r => r.Path)));
        check(rules.SequenceEqual(before), "the rules themselves are not touched");
        string[] items = [@"bin\x", @"a\bin\x", "bin", @".vs\x", "Thumbs.db", @"q\Thumbs.db", @"x\cache\y", @"q\x\cache\y", @"cache\y", @"foo1\x", @"q\foo2\x", "food", "x.tmp", @"q\x.tmp", "x.bak", "own", @"own\x", @"q\once\x", @"once\x", @"skip\x", "ok.txt"];
        string? wrong = folders.SelectMany(f => items.Select(i => f + '\\' + i)).FirstOrDefault(p => Selection.IsIncluded(before, p) != Selection.IsIncluded(after, p));
        check(wrong is null, "condensing changes nothing if all folders have the patterns: " + wrong);
        check(!Selection.Widened(before, after), "condensing is no wider selection");
        check(Selection.Widened(before, after.Where(r => r.Path != "*.tmp").ToList()) && Selection.Widened(before, after.Where(r => r.Path != @"*\bin\").ToList()), "a pattern that is gone is one");
        check(Selection.Condense(after).Found.Count == 0, "nothing left to condense");

        // Patterns that count from the selected folder; the others were condensed before, as with 0.4.56.
        string[] anchored = [@"Claude\cache\", @"Claude\.credentials.json", @"$Recycle.Bin\", @"FileZillaPortable\App\", @"Claude\*.log"];
        var second = after.Concat(folders.SelectMany(f => anchored.Select(a => Out($@"{f}\{a}")))).ToList();
        var (short2, found2, _) = Selection.Condense(second);
        check(found2.Count == 5 && found2.All(f => f.Count == 3 && f.Pattern[0] == '\\') && short2.Count == after.Count + 5, "anchored patterns are found: " + string.Join(", ", found2));
        string[] more = [@"Claude\cache\x", @"q\Claude\cache\x", @"Claude\.credentials.json", @"$Recycle.Bin\x", @"q\$Recycle.Bin\x", @"FileZillaPortable\App\x", @"FileZillaPortable\Data\x", @"Claude\a.log", @"Claude\q\a.log", @"q\Claude\a.log"];
        wrong = folders.SelectMany(f => more.Concat(items).Select(i => f + '\\' + i)).FirstOrDefault(p => Selection.IsIncluded(second, p) != Selection.IsIncluded(short2, p));
        check(wrong is null, "anchored patterns back up the same: " + wrong);
        check(!Selection.Widened(second, short2), "anchored patterns are no wider selection");
        check(Selection.Widened(second, short2.Where(r => r.Path != @"\Claude\*.log").ToList()), "an anchored pattern that is gone is one");
        check(Selection.Condense([.. short2, Out(@"C:\a\Claude\cache\")]) is { Found: [(@"\Claude\cache\", 1)] } single && single.Rules.Count == short2.Count, "a single entry goes if its pattern is there");
        // The folder these were written out for is not selected any more.
        List<SelectionRule> left = [In(@"C:\a"), In(@"D:\b\c"), Out("*.tmp"), Out(@"C:\x\Claude\cache\"), Out(@"C:\x\*\bin\"), Out(@"C:\a\own"), Out(@"D:\b\*.log"), Out(@"D:\b")];
        var (short3, none, unused) = Selection.Condense(left);
        check(none.Count == 0 && unused.SequenceEqual([@"C:\x\*\bin\", @"C:\x\Claude\cache\"]) && short3.Count == 6 && !Selection.Widened(left, short3), "exclusions without their folder go: " + string.Join(", ", unused));
        check(Selection.Condense(left, keepUnused: true).Unused.Count == 0 && Selection.Condense([Out(@"C:\x\y")]).Unused.Count == 0, "selection lists keep them");
        // A folder ticked inside an excluded one stays ticked.
        List<SelectionRule> inside = [In(@"C:\a"), In(@"D:\b"), Out(@"C:\a\x\y\"), Out(@"D:\b\x\y\"), In(@"C:\a\x\y\keep")];
        check(Selection.Condense(inside).Found.Count == 0, "an exception below an exclusion is respected");
        check(Selection.Condense([In(@"C:\a"), Out(@"C:\a\bin\"), Out(@"C:\a\*.tmp"), Out(@"C:\a\*\obj\"), Out("*.x")]).Found.Count == 0, "entries typed for one folder stay");
    }

    private static void TextFile(Action<bool, string> check)
    {
        static string Show(IEnumerable<SelectionRule> rules) => string.Join(" ", rules.Select(r => r.Kind + ":" + r.Path).Order(StringComparer.Ordinal));
        List<SelectionRule> rules = [Out(@"*\bin\"), In(@"C:\Ordner\XYZ"), Out(@"C:\Ordner\Blabla"), Out("*.tmp"), new() { Path = @"C:\Ordner\XYZ\ü", Kind = RuleKind.Skip }];
        string text = Selection.ToText(rules);
        check(text == "[Include]\r\nC:\\Ordner\\XYZ\r\n\r\n[Exclude]\r\nC:\\Ordner\\Blabla\r\n*.tmp\r\n*\\bin\\\r\n\r\n[Skip]\r\nC:\\Ordner\\XYZ\\ü\r\n", "text file: " + text);
        check(Selection.FromText(text, out var back) is null && Show(back) == Show(rules), "the same after reading: " + Show(back));
        check(Selection.ToText([Out(@"C:\a"), Out("*.tmp")]) == "C:\\a\r\n*.tmp\r\n", "only exclusions need no heading");
        check(Selection.FromText("C:\\a\n\n*.tmp\nC:\\a\\\n[exclude]\n[ab]", out var plain) is null && Show(plain) == @"Exclude:*.tmp Exclude:C:\a Exclude:[ab]", "plain lines are exclusions: " + Show(plain));
        check(Selection.FromText("[Include]\nC:\\a\n*.tmp", out _) == "*.tmp", "a pattern cannot be included");
        var utf8 = new System.Text.UTF8Encoding(true);
        check(new[] { utf8.GetBytes("ü"), [.. utf8.GetPreamble(), .. utf8.GetBytes("ü")], [0xFC], System.Text.Encoding.Unicode.GetPreamble().Concat(System.Text.Encoding.Unicode.GetBytes("ü")).ToArray() }.All(b => Selection.Decode(b) == "ü"), "encodings");
    }
}
