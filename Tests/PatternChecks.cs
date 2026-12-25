using C2ZipZip.Core;

static class PatternChecks
{
    public static void Run(Action<bool, string> check)
    {
        string[] excluded =
        [
            @"\VisualStudio\", @"\FileZillaPortable\App\", @"*\bin\", @"*\.vs\", @"*\Code Cache\", "*.pyc", "*.user",
            @"*\~$*", @"*\thumbs.db", @"\System Volume Information\", @"\$Recycle.Bin\", @"\Claude\.credentials.json",
            @"\Claude\cache\", @"*\.claude\worktrees\", @"*\plugins\cache\", ".git",
        ];
        var rules = new List<SelectionRule> { new() { Path = @"D:\Daten", Kind = RuleKind.Include } };
        rules.AddRange(excluded.Select(p => new SelectionRule { Path = p, Kind = RuleKind.Exclude }));
        void Out(string path, bool folder = false) => check(!Selection.IsIncluded(rules, path, folder), "should be excluded: " + path);
        void In(string path, bool folder = false) => check(Selection.IsIncluded(rules, path, folder), "should be kept: " + path);

        foreach (string pattern in excluded) check(Selection.IsPattern(pattern) && Selection.Normalize(pattern) == pattern, "is a pattern: " + pattern);
        Out(@"D:\Daten\VisualStudio", true); Out(@"D:\Daten\VisualStudio\a.cs"); In(@"D:\Daten\x\VisualStudio\a.cs"); In(@"D:\Daten\VisualStudio");
        Out(@"D:\Daten\FileZillaPortable\App\a.exe"); In(@"D:\Daten\FileZillaPortable\Data\a.xml");
        Out(@"D:\Daten\bin\a.dll"); Out(@"D:\Daten\p\q\BIN\a.dll"); In(@"D:\Daten\p\cabin\a.dll"); In(@"D:\Daten\p\bin"); Out(@"D:\Daten\p\bin", true);
        Out(@"D:\Daten\p\.vs\x"); Out(@"D:\Daten\p\Code Cache\x"); Out(@"D:\Daten\p\a.pyc"); Out(@"D:\Daten\p\App.csproj.user");
        Out(@"D:\Daten\p\~$Brief.docx"); Out(@"D:\Daten\~$a.xlsx"); Out(@"D:\Daten\p\Thumbs.db"); In(@"D:\Daten\p\mythumbs.db");
        Out(@"D:\Daten\System Volume Information\x"); Out(@"D:\Daten\$Recycle.Bin\x");
        Out(@"D:\Daten\Claude\.credentials.json"); In(@"D:\Daten\Claude\sub\.credentials.json");
        Out(@"D:\Daten\Claude\cache\x"); In(@"D:\Daten\Claude\cachefile");
        Out(@"D:\Daten\a\.claude\worktrees\w\f"); Out(@"D:\Daten\.claude\worktrees\f"); Out(@"D:\Daten\a\plugins\cache\f"); Out(@"D:\Daten\a\.git\HEAD");

        var merged = new List<SelectionRule> { new() { Path = "*.TMP", Kind = RuleKind.Exclude } };
        Selection.Merge(merged, [new() { Path = "*.tmp", Kind = RuleKind.Exclude }, new() { Path = ".git", Kind = RuleKind.Exclude }]);
        check(Selection.TryParse("*\\bin\\\r\n\r\n  *.pyc \n\"D:/x/\"", RuleKind.Exclude, out var parsed) && parsed.Select(r => r.Path).SequenceEqual([@"*\bin\", "*.pyc", @"D:\x"]), "pasted lines");
        check(!Selection.TryParse(".git", RuleKind.Include, out _), "a name cannot be included");
        check(merged.Count == 2, "profiles add up without duplicates");
    }
}
