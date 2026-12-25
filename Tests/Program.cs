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
var used = Directory.EnumerateFiles(root, "*.xaml").SelectMany(file => Regex.Matches(File.ReadAllText(file), "local:Loc (\\w+)").Select(m => m.Groups[1].Value)).Concat(Directory.EnumerateFiles(root, "*.cs")
    .SelectMany(file => Regex.Matches(File.ReadAllText(file),
        "L\\.Text\\(\"(\\w+)\"|\"((?:Command|Group|Menu|Column|Language|Design)[A-Z]\\w*)\"")
        .Select(m => m.Groups.Values.Skip(1).First(g => g.Success).Value))).Distinct();
foreach (string key in used) Check(en.ContainsKey(key), "missing text: " + key);

// Settings survive a round trip; a damaged file is preserved.
string temp = Directory.CreateTempSubdirectory("c2zipzip-check").FullName;
try
{
    var store = new SettingsStore(temp);
    Check(store.Load(out _).Design == AppSettings.Dark, "default design is dark");
    store.Save(new AppSettings { Design = AppSettings.Light, Language = "de" });
    var loaded = store.Load(out _);
    Check(loaded is { Design: AppSettings.Light, Language: "de" }, "settings round trip");
    File.WriteAllText(store.File, "{ broken");
    Check(store.Load(out string? copy).Design == AppSettings.Dark && File.ReadAllText(copy!) == "{ broken", "damaged file kept");
}
finally { Directory.Delete(temp, recursive: true); }

Console.WriteLine(failures == 0 ? $"OK ({en.Count} texts)" : $"{failures} failure(s)");
return failures == 0 ? 0 : 1;

Dictionary<string, string> Load(string code) => JsonSerializer.Deserialize<Dictionary<string, string>>(
    File.ReadAllBytes(Path.Combine(root, "Core", "Languages", code + ".json")))!;
