using System.Text.Json;
using System.Text.RegularExpressions;
using C2ZipZip.Core;

// Run: dotnet run --project Tests
string root = AppContext.BaseDirectory;
while (!File.Exists(Path.Combine(root, "c2ZipZip.slnx"))) root = Path.GetDirectoryName(root.TrimEnd(Path.DirectorySeparatorChar))!;
int failures = 0;
void Check(bool ok, string name) { if (!ok) { failures++; Console.WriteLine("FAIL " + name); } }

var de = Load("de");
var en = Load("en");
Check(de.Keys.Order().SequenceEqual(en.Keys.Order()), "de and en have the same keys");
Check(de.Values.Concat(en.Values).All(v => v.Length > 0), "no empty texts");

// Every key used in XAML or code exists.
var used = Directory.EnumerateFiles(root, "*.xaml").SelectMany(file => Regex.Matches(File.ReadAllText(file), "local:Loc (\\w+)").Select(m => m.Groups[1].Value)).Concat(Directory.EnumerateFiles(root, "*.cs").Concat(Directory.EnumerateFiles(Path.Combine(root, "Core"), "*.cs"))
    .SelectMany(file => Regex.Matches(File.ReadAllText(file),
        "L\\.Text\\(\"(\\w+)\"(?!\\s*\\+)|\"((?:Command|Group|Menu|Column|Language|Design)[A-Z]\\w*)\"")
        .Select(m => m.Groups.Values.Skip(1).First(g => g.Success).Value))).Distinct();
foreach (string key in used) Check(en.ContainsKey(key), "missing text: " + key);

// Keys built from enum names exist too.
foreach (string key in Enum.GetNames<KeepUnit>().Select(n => "Unit" + n).Concat(Enum.GetNames<Compression>().Select(n => "Compression" + n))
    .Concat(Enum.GetNames<ExistingFiles>().Select(n => "Existing" + n)).Concat(Enum.GetNames<StorageState>().Select(n => "State" + n)).Concat(Enum.GetNames<RuleKind>().Select(n => "Rule" + n))
    .Concat(new[] { "FolderSettings", "FolderCatalog", "FolderLogs", "FolderSettingsBackup", "FolderBackups", "FolderStaging", "ArchiveSettings", "ArchiveBeforeRestore" })
    .Concat(Enum.GetNames<StorageSymbol>().SelectMany(n => new[] { "Storage" + n, "Storage" + n + "Text" }))
    .Concat(Enum.GetNames<RunStatus>().Select(n => "Status" + n)).Concat(Enum.GetNames<RunType>().SelectMany(n => new[] { n, "JobType" + n })))
    Check(en.ContainsKey(key), "missing text: " + key);

// Settings survive a round trip; a damaged file is preserved.
string temp = Directory.CreateTempSubdirectory("c2zipzip-check").FullName;
try
{
    var store = new SettingsStore(temp);
    Check(store.Load(out _).Design == AppSettings.Dark, "default design is dark");
    store.Save(new AppSettings { Design = AppSettings.Light, Language = "de" });
    var loaded = store.Load(out _);
    Check(loaded is { Design: AppSettings.Light, Language: "de" }, "settings round trip");
    File.WriteAllText(store.File, "{\"Design\":\"light\"}", new System.Text.UTF8Encoding(true));
    Check(store.Load(out string? none).Design == AppSettings.Light && none is null, "byte order mark is accepted");
    File.WriteAllText(store.File, "{ broken");
    Check(store.Load(out string? copy).Design == AppSettings.Dark && File.ReadAllText(copy!) == "{ broken", "damaged file kept");
}
finally { Directory.Delete(temp, recursive: true); }

// Selection rules: the click cycle at top level and below a ticked folder.
var rules = new List<SelectionRule>();
void Click(string path) => Selection.Cycle(rules, path);
NodeState State(string path) => Selection.State(rules, path);
Click(@"C:\Data"); Check(State(@"C:\Data") == NodeState.Checked && State(@"C:\Data\a\b") == NodeState.Checked, "tick is inherited");
Check(State(@"C:\") == NodeState.Partial, "parent is partial");
Click(@"C:\Data\junk"); Check(State(@"C:\Data\junk") == NodeState.Excluded && State(@"C:\Data") == NodeState.Partial, "second state is the cross");
Check(!Selection.IsIncluded(rules, @"C:\Data\junk\x.txt") && Selection.IsIncluded(rules, @"C:\Data\x.txt"), "cross excludes the subtree");
Check(!Selection.IsIncluded(rules, @"C:\DataOther\x.txt"), "prefix is not a parent");
Click(@"C:\Data\junk"); Check(State(@"C:\Data\junk") == NodeState.Empty && !Selection.IsIncluded(rules, @"C:\Data\junk"), "third state is empty");
Click(@"C:\Data\junk"); Check(State(@"C:\Data") == NodeState.Checked && rules.Count == 1, "cycle starts again");
Click(@"C:\Data"); Check(State(@"C:\Data") == NodeState.Excluded, "top level cross");
Click(@"C:\Data"); Check(State(@"C:\Data") == NodeState.Empty && rules.Count == 0, "top level empty");
Click(@"C:\"); rules.Add(new() { Path = "*.tmp", Kind = RuleKind.Exclude });
Check(!Selection.IsIncluded(rules, @"C:\a\b.TMP") && Selection.IsIncluded(rules, @"C:\a\b.txt"), "pattern applies everywhere");

// Storage marker: another target is not accepted as this one.
string folder = Directory.CreateTempSubdirectory("c2zipzip-storage").FullName;
try
{
    var first = new StorageTarget { Path = folder };
    Check(StorageProbe.Attach(first, true, []) && StorageProbe.Check(first).State == StorageState.Online, "attach");
    Check(!StorageProbe.Attach(new StorageTarget { Path = folder }, true, [first.Id]), "target already in use");
    var again = new StorageTarget { Path = folder };
    Check(StorageProbe.Attach(again, true, []) && again.Id == first.Id, "re-added storage keeps its identity");
    Check(StorageProbe.Check(new StorageTarget { Path = folder }).State == StorageState.WrongTarget, "wrong target");
    Check(StorageProbe.Check(new StorageTarget { Path = folder + "-missing" }).State == StorageState.Offline, "offline");
    var data = new DataStore(folder);
    data.Save(new BackupData { Jobs = [new JobDefinition { Name = "j", Rules = rules }] });
    Check(data.Load(out _).Jobs[0].Rules.Count == rules.Count, "job round trip");
}
finally { Directory.Delete(folder, recursive: true); }

RelocateChecks.Run(Check);
SetChecks.Run(Check);
// A whole drive is a source of its own, not a folder below itself.
Check(Selection.Sources([new() { Path = @"D:\", Kind = RuleKind.Include }, new() { Path = @"D:\Daten", Kind = RuleKind.Include }]).SequenceEqual([@"D:\"]), "drive as source");
FeedChecks.Run(Check);
InventoryChecks.Run(Check);
WidenChecks.Run(Check);
EmptyChecks.Run(Check);
AutoBackupChecks.Run(Check);
ProgressChecks.Run(Check);
FolderChecks.Run(Check);
PatternChecks.Run(Check);
CombineChecks.Run(Check);
IgnoreChecks.Run(Check);
OverviewChecks.Run(Check);
UploadChecks.Run(Check);
VerifyChecks.Run(Check);
CheckClientChecks.Run(Check);
BackupChecks.Run(Check);
ShadowChecks.Run(Check);
ResumeChecks.Run(Check);
FullDueChecks.Run(Check);
MirrorChecks.Run(Check);
KeptChecks.Run(Check);
PackingChecks.Run(Check);
RestoreChecks.Run(Check);
StagingChecks.Run(Check);
Console.WriteLine(failures == 0 ? $"OK ({en.Count} texts)" : $"{failures} failure(s)");
return failures == 0 ? 0 : 1;

Dictionary<string, string> Load(string code) => JsonSerializer.Deserialize<Dictionary<string, string>>(
    File.ReadAllBytes(Path.Combine(root, "Core", "Languages", code + ".json")))!;
