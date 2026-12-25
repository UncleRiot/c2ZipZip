namespace C2ZipZip.Core;

/// <summary>Include: tick. Exclude: red cross. Skip: empty box below a ticked folder.</summary>
public enum RuleKind { Include, Exclude, Skip }
public enum NodeState { Empty, Checked, Excluded, Partial }

public sealed class SelectionRule
{
    public string Path { get; set; } = "";
    public RuleKind Kind { get; set; }
}

// ANCHOR SELECTION_RULES: single source for what a job backs up. Tree, "Selection Details"
// and later the backup engine all read the same rules.
public static class Selection
{
    private const StringComparison Ignore = StringComparison.OrdinalIgnoreCase;

    private static bool IsAbsolute(string text) =>
        text.Length >= 2 && (text[1] == ':' || text.StartsWith(@"\\", StringComparison.Ordinal));

    /// <summary>Everything that is not a full path, or contains wildcards, is matched as a pattern.</summary>
    public static bool IsPattern(string text) =>
        text.Length > 0 && (text.AsSpan().IndexOfAny('*', '?') >= 0 || !IsAbsolute(text));

    public static string Normalize(string path)
    {
        path = path.Trim().Replace('/', '\\');
        if (IsPattern(path)) return path;
        if (path.Length == 2 && path[1] == ':') return path + '\\';
        return path.Length > 3 ? path.TrimEnd('\\') : path;
    }

    public static bool IsBelow(string child, string parent) =>
        child.Length > parent.Length && child.StartsWith(parent.EndsWith('\\') ? parent : parent + '\\', Ignore);

    private static RuleKind? Own(IEnumerable<SelectionRule> rules, string path) =>
        rules.FirstOrDefault(r => r.Path.Equals(path, Ignore))?.Kind;

    private static RuleKind? Inherited(IEnumerable<SelectionRule> rules, string path) =>
        rules.Where(r => !IsPattern(r.Path) && IsBelow(path, r.Path)).MaxBy(r => r.Path.Length)?.Kind;

    public static NodeState State(IReadOnlyCollection<SelectionRule> rules, string path)
    {
        var effective = Own(rules, path) ?? Inherited(rules, path);
        bool selected = effective == RuleKind.Include;
        if (rules.Any(r => !IsPattern(r.Path) && IsBelow(r.Path, path) && (r.Kind == RuleKind.Include) != selected))
            return NodeState.Partial;
        return selected ? NodeState.Checked : effective == RuleKind.Exclude ? NodeState.Excluded : NodeState.Empty;
    }

    /// <summary>One click: tick → red cross → empty → tick. A partly selected node gets ticked.</summary>
    public static void Cycle(List<SelectionRule> rules, string path)
    {
        var state = State(rules, path);
        rules.RemoveAll(r => !IsPattern(r.Path) && (r.Path.Equals(path, Ignore) || IsBelow(r.Path, path)));
        var inherited = Inherited(rules, path);
        RuleKind? next = state switch
        {
            NodeState.Checked => RuleKind.Exclude,
            NodeState.Excluded when inherited == RuleKind.Include => RuleKind.Skip,
            NodeState.Excluded when inherited == RuleKind.Exclude => RuleKind.Include,
            NodeState.Excluded => null,
            _ => RuleKind.Include,
        };
        // A rule that only repeats what the parent says is not stored.
        if (next is { } kind && kind != inherited) rules.Add(new SelectionRule { Path = path, Kind = kind });
    }

    /// <summary>True if the path is backed up. Exclude patterns apply to every folder on the way.</summary>
    public static bool IsIncluded(IReadOnlyCollection<SelectionRule> rules, string path, bool isFolder = false)
    {
        if ((Own(rules, path) ?? Inherited(rules, path)) != RuleKind.Include) return false;
        var patterns = rules.Where(r => r.Kind != RuleKind.Include && IsPattern(r.Path)).Select(r => r.Path).ToList();
        if (patterns.Count == 0) return true;
        // "\folder\" counts from a selected source, so every selected folder above the path is one.
        var sources = rules.Where(r => r.Kind == RuleKind.Include && !IsPattern(r.Path) && IsBelow(path, r.Path))
            .Select(r => r.Path.TrimEnd('\\').Length).ToList();

        return !Hits(patterns, sources, path, isFolder);
    }

    // True if a pattern matches the path or a folder above it.
    private static bool Hits(List<string> patterns, List<int> sources, string path, bool isFolder)
    {
        for (int end = path.IndexOf('\\'); end >= 0;)
        {
            int next = path.IndexOf('\\', end + 1);
            string item = next < 0 ? path : path[..next];
            if (item.Length > end + 1 && patterns.Any(p => Matches(p, item, next >= 0 || isFolder, sources))) return true;
            end = next;
        }
        return false;
    }

    // ANCHOR IGNORE_WARNINGS: which problems a job does not report as warnings.
    public static bool IsIgnored(JobDefinition job, string path, bool isFolder, bool locked)
    {
        if (locked && job.IgnoreLocked) return true;
        var rules = job.IgnoreRules.Select(r => r.Path).ToList();
        if (rules.Any(r => !IsPattern(r) && (path.Equals(r, Ignore) || IsBelow(path, r)))) return true;
        var sources = job.Rules.Where(r => r.Kind == RuleKind.Include && !IsPattern(r.Path) && IsBelow(path, r.Path))
            .Select(r => r.Path.TrimEnd('\\').Length).ToList();
        return Hits(rules.Where(IsPattern).ToList(), sources, path, isFolder);
    }

    // ANCHOR EXCLUDE_PATTERNS: the filter format of FreeFileSync.
    //   *.tmp, .git        name, at any depth
    //   *\bin\             folder, at any depth
    //   \Claude\cache\     counted from a selected source folder
    //   a trailing \       folders only
    private static bool Matches(string pattern, string item, bool isFolder, List<int> sources)
    {
        if (pattern.EndsWith('\\'))
        {
            if (!isFolder) return false;
            pattern = pattern.TrimEnd('\\');
        }
        if (pattern.Length == 0) return false;
        if (!pattern.Contains('\\')) return Like(pattern, item[(item.LastIndexOf('\\') + 1)..]);
        if (IsAbsolute(pattern)) return Like(pattern, item);
        foreach (int length in sources)
        {
            if (item.Length <= length) continue;
            string relative = item[length..];
            if (pattern.StartsWith(@"*\", StringComparison.Ordinal))
            {
                // "*\bin" also means a "bin" directly in the source.
                if (Like(pattern, relative) || Like(pattern[1..], relative)) return true;
            }
            else if (Like(pattern[0] == '\\' ? pattern : '\\' + pattern, relative)) return true;
        }
        return false;
    }

    // Own matcher: * and ? only, crossing folders; a backslash is an ordinary character.
    private static bool Like(string pattern, string text)
    {
        int p = 0, t = 0, star = -1, resume = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length && pattern[p] == '*') { star = p++; resume = t; }
            else if (p < pattern.Length && (pattern[p] == '?' || char.ToUpperInvariant(pattern[p]) == char.ToUpperInvariant(text[t]))) { p++; t++; }
            else if (star >= 0) { p = star + 1; t = ++resume; }
            else return false;
        }
        while (p < pattern.Length && pattern[p] == '*') p++;
        return p == pattern.Length;
    }

    /// <summary>True if something is selected now that was not before. More exclusions do not count.</summary>
    public static bool Widened(IReadOnlyCollection<SelectionRule> before, IReadOnlyCollection<SelectionRule> now)
    {
        static List<SelectionRule> Paths(IEnumerable<SelectionRule> rules) => rules.Where(r => !IsPattern(r.Path)).ToList();
        var oldPaths = Paths(before);
        var newPaths = Paths(now);
        return newPaths.Any(r => r.Kind == RuleKind.Include && !IsIncluded(oldPaths, r.Path))
            || oldPaths.Any(r => r.Kind != RuleKind.Include && IsIncluded(newPaths, r.Path))
            || before.Where(r => IsPattern(r.Path)).Any(old => !now.Any(r => r.Path.Equals(old.Path, Ignore)));
    }

    /// <summary>The selected folders and files to walk; one below another is reached through it.</summary>
    public static List<string> Sources(IReadOnlyCollection<SelectionRule> rules)
    {
        var includes = rules.Where(r => r.Kind == RuleKind.Include && !IsPattern(r.Path)).Select(r => r.Path).ToList();
        return includes.Where(p => !includes.Any(other => IsBelow(p, other))).ToList();
    }

    /// <summary>Adds rules that are not there yet. Existing rules of the same text win.</summary>
    public static void Merge(List<SelectionRule> rules, IEnumerable<SelectionRule> more)
    {
        foreach (var rule in more)
            if (!rules.Any(r => r.Path.Equals(rule.Path, Ignore))) rules.Add(new SelectionRule { Path = rule.Path, Kind = rule.Kind });
    }

    /// <summary>Turns typed or pasted text into rules, one per line. Empty lines are ignored.</summary>
    /// <returns>False if a line cannot be used for this kind (patterns only work as exclusion).</returns>
    public static bool TryParse(string text, RuleKind kind, out List<SelectionRule> rules)
    {
        rules = [];
        foreach (string line in text.Split('\n'))
        {
            string path = Normalize(line.Trim().Trim('"'));
            if (path.Length == 0) continue;
            if (kind != RuleKind.Exclude && IsPattern(path)) return false;
            rules.Add(new SelectionRule { Path = path, Kind = kind });
        }
        return true;
    }
}
