namespace C2ZipZip.Core;

// ANCHOR SHADOW_PATHS: which drives can have a shadow copy, and where a file lies inside it.
public static class ShadowPaths
{
    /// <summary>The drive roots of the included sources, like "C:\"; network paths have none.</summary>
    public static IReadOnlyList<string> Volumes(IEnumerable<SelectionRule> rules) =>
        rules.Where(r => r.Kind == RuleKind.Include && r.Path.Length >= 2 && r.Path[1] == ':' && char.IsAsciiLetter(r.Path[0]))
            .Select(r => char.ToUpperInvariant(r.Path[0]) + @":\").Distinct().Order().ToList();

    /// <summary>devices: drive root to the device of its shadow copy. Null if the file has none.</summary>
    public static string? Map(IReadOnlyDictionary<string, string> devices, string path) =>
        path.Length > 3 && devices.TryGetValue(char.ToUpperInvariant(path[0]) + @":\", out var device) ? device.TrimEnd('\\') + path[2..] : null;
}
