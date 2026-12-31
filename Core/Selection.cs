namespace C2ZipZip.Core;

/// <summary>Include: tick. Exclude: red cross. Skip: empty box below a ticked folder.</summary>
public enum RuleKind { Include, Exclude, Skip }
public enum NodeState { Empty, Checked, Excluded, Partial }

public sealed class SelectionRule
{
    public string Path { get; set; } = "";
    public RuleKind Kind { get; set; }
    /// <summary>Ticked by hand where a pattern leaves it out; only such a rule beats patterns.</summary>
    public bool Forced { get; set; }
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
    public static void Cycle(List<SelectionRule> rules, string path, bool isFolder = true, IReadOnlyCollection<SelectionRule>? shared = null)
    {
        // The patterns of linked lists count, but are never changed here.
        List<SelectionRule> All(IEnumerable<SelectionRule> own) => [.. own, .. shared ?? []];
        // ANCHOR PATTERN_EXCEPTION: a tick beats a pattern, for this folder or file only. Where a pattern leaves
        // it out, a click ticks it; the next click takes the tick back and the pattern counts again.
        if (ExcludedBy(All(rules), path, isFolder) is not null)
        {
            rules.RemoveAll(r => !IsPattern(r.Path) && (r.Path.Equals(path, Ignore) || IsBelow(r.Path, path)));
            rules.Add(new SelectionRule { Path = path, Kind = RuleKind.Include, Forced = true });
            return;
        }
        var without = rules.Where(r => IsPattern(r.Path) || !r.Path.Equals(path, Ignore) && !IsBelow(r.Path, path)).ToList();
        if (rules.Any(r => r.Forced && r.Path.Equals(path, Ignore)) && State(rules, path) == NodeState.Checked && ExcludedBy(All(without), path, isFolder) is not null)
        {
            rules.RemoveAll(r => !without.Contains(r));
            return;
        }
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

        return !Hits(patterns, sources, path, isFolder, Ticked(rules, path));
    }

    // Down to the deepest ticked folder above the path (or the path itself) patterns do not count.
    private static int Ticked(IEnumerable<SelectionRule> rules, string path) =>
        rules.Where(r => r.Forced && r.Kind == RuleKind.Include && !IsPattern(r.Path) && (r.Path.Equals(path, Ignore) || IsBelow(path, r.Path)))
            .Select(r => r.Path.TrimEnd('\\').Length).DefaultIfEmpty(0).Max();

    // ANCHOR PATTERN_STATE: what the views show, so that they never tick what a pattern leaves out.
    /// <summary>The pattern that leaves out a path which the path rules select; null if none does.</summary>
    public static string? ExcludedBy(IReadOnlyCollection<SelectionRule> rules, string path, bool isFolder)
    {
        if ((Own(rules, path) ?? Inherited(rules, path)) != RuleKind.Include) return null;
        var sources = rules.Where(r => r.Kind == RuleKind.Include && !IsPattern(r.Path) && IsBelow(path, r.Path))
            .Select(r => r.Path.TrimEnd('\\').Length).ToList();
        return rules.Where(r => r.Kind != RuleKind.Include && IsPattern(r.Path)).Select(r => r.Path)
            .FirstOrDefault(p => Hits([p], sources, path, isFolder, Ticked(rules, path)));
    }

    /// <summary>What patterns without wildcards really leave out below a folder. Only places that can be told
    /// without searching are looked at: counted from a source, or a name directly in the folder.</summary>
    public static IEnumerable<string> PatternHits(IReadOnlyCollection<SelectionRule> rules, string folder, Func<string, bool, bool>? exists = null)
    {
        exists ??= (path, onlyFolder) => Directory.Exists(path) || !onlyFolder && File.Exists(path);
        var sources = rules.Where(r => r.Kind == RuleKind.Include && !IsPattern(r.Path)).Select(r => r.Path.TrimEnd('\\')).ToList();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pattern in rules.Where(r => r.Kind != RuleKind.Include && IsPattern(r.Path)).Select(r => r.Path))
        {
            if (pattern.AsSpan().IndexOfAny('*', '?') >= 0) continue;
            string relative = pattern.Trim('\\');
            if (relative.Length == 0) continue;
            var places = pattern.TrimEnd('\\').Contains('\\') ? sources : [folder.TrimEnd('\\')];
            foreach (var place in places)
            {
                string path = place + '\\' + relative;
                if (IsBelow(path, folder) && ExcludedBy(rules, path, true) is not null && exists(path, pattern.EndsWith('\\')) && found.Add(path))
                    yield return path;
            }
        }
    }

    /// <summary>The state of the box, patterns included.</summary>
    public static NodeState Shown(IReadOnlyCollection<SelectionRule> rules, string path, bool isFolder, Func<string, bool, bool>? exists = null)
    {
        var state = State(rules, path);
        if (state is NodeState.Empty or NodeState.Excluded) return state;
        if (ExcludedBy(rules, path, isFolder) is not null)
            // Something ticked inside is backed up in spite of the pattern.
            return rules.Any(r => r.Forced && r.Kind == RuleKind.Include && IsBelow(r.Path, path)) ? NodeState.Partial : NodeState.Excluded;
        return state == NodeState.Checked && isFolder && PatternHits(rules, path, exists).Any() ? NodeState.Partial : state;
    }

    /// <summary>The pattern an exception stands against; null if no pattern asks for it.</summary>
    public static string? ExceptionFrom(IReadOnlyCollection<SelectionRule> rules, SelectionRule exception) =>
        ExcludedBy(rules.Where(r => r != exception).Append(new SelectionRule { Path = exception.Path, Kind = RuleKind.Include }).ToList(),
            exception.Path, isFolder: !File.Exists(exception.Path));

    public static void RemovePattern(List<SelectionRule> rules, string pattern)
    {
        rules.RemoveAll(r => r.Kind != RuleKind.Include && r.Path.Equals(pattern, Ignore));
        Settle(rules);
    }

    /// <summary>Exceptions without their pattern go, or stay as the plain tick they still have to be.</summary>
    public static void Settle(List<SelectionRule> rules, IReadOnlyCollection<SelectionRule>? shared = null)
    {
        foreach (var exception in rules.Where(r => r.Forced).ToList())
        {
            if (ExceptionFrom([.. rules, .. shared ?? []], exception) is not null) continue;
            exception.Forced = false;
            if (Inherited(rules.Where(r => r != exception), exception.Path) == RuleKind.Include) rules.Remove(exception);
        }
    }

    // True if a pattern matches the path or a folder above it.
    private static bool Hits(List<string> patterns, List<int> sources, string path, bool isFolder, int ticked = 0)
    {
        for (int end = path.IndexOf('\\'); end >= 0;)
        {
            int next = path.IndexOf('\\', end + 1);
            string item = next < 0 ? path : path[..next];
            if (item.Length > end + 1 && item.Length > ticked && patterns.Any(p => Matches(p, item, next >= 0 || isFolder, sources))) return true;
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
        return newPaths.Any(r => r.Kind == RuleKind.Include && (!IsIncluded(oldPaths, r.Path) || !IsIncluded(before, r.Path, isFolder: true)))
            || oldPaths.Any(r => r.Kind != RuleKind.Include && IsIncluded(newPaths, r.Path) && IsIncluded(now, r.Path, isFolder: true))
            // A condensed pattern still leaves out what the longer one did; one without a selected folder left out nothing.
            || before.Where(r => IsPattern(r.Path) && (!IsAbsolute(r.Path) || Touches(r.Path, newPaths))).Any(old => !now.Any(r => r.Path.Equals(old.Path, Ignore) || r.Kind != RuleKind.Include && (Generalizes(r.Path, old.Path)
                || r.Path.StartsWith('\\') && !IsAbsolute(r.Path) && newPaths.Any(p => p.Kind == RuleKind.Include && old.Path.Equals(p.Path.TrimEnd('\\') + r.Path, Ignore)))));
    }

    // The full path or pattern can hit something in, or above, a selected folder.
    private static bool Touches(string text, IEnumerable<SelectionRule> rules)
    {
        int wild = text.IndexOfAny(['*', '?']);
        string folder = wild < 0 ? text.TrimEnd('\\') : text[..Math.Max(0, text.LastIndexOf('\\', wild))];
        return rules.Where(r => r.Kind == RuleKind.Include && !IsPattern(r.Path)).Select(r => r.Path.TrimEnd('\\'))
            .Any(s => s.Equals(folder, Ignore) || IsBelow(folder, s) || IsBelow(s, folder));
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
        // "C:\x\" and "C:\x" are the same folder.
        var known = rules.Select(r => Normalize(r.Path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in more)
            if (known.Add(Normalize(rule.Path))) rules.Add(new SelectionRule { Path = rule.Path, Kind = rule.Kind, Forced = rule.Forced });
    }

    // ANCHOR COMBINE_LISTS: several selection lists in one job. What one list selects is backed up, even if another
    // leaves the folder out. Patterns are taken over once, as they were written, and count for the whole job.
    /// <returns>Patterns that also reach folders of another list which does not have them.</returns>
    public static List<string> Combine(List<SelectionRule> rules, IEnumerable<IReadOnlyCollection<SelectionRule>> lists)
    {
        var all = lists.Prepend(rules.ToList()).ToList();
        var groups = all.Where(l => Sources(l).Count > 0).ToList();
        var general = all.Except(groups).SelectMany(l => l).ToList();
        if (groups.Count < 2)
        {
            foreach (var list in all.Skip(1)) Merge(rules, list);
            return [];
        }

        static bool Has(IEnumerable<SelectionRule> list, string text) => list.Any(r => r.Path.Equals(text, Ignore));
        // The same text means the same only if it does not depend on where the list begins.
        var starts = groups.SelectMany(Sources).ToList();
        bool Same(IReadOnlyCollection<SelectionRule> list, string text) => Has(list, text)
            && (text.StartsWith(@"*\", StringComparison.Ordinal) || !text.TrimEnd('\\').Contains('\\') || IsAbsolute(text))
            && !Sources(list).Any(s => Hits([text], starts.Where(o => IsBelow(s, o)).Select(o => o.TrimEnd('\\').Length).ToList(), s, false));

        rules.Clear();
        var paths = groups.SelectMany(g => g).Select(r => r.Path).Where(p => !IsPattern(p));
        // "\cache\" counts from every selected folder, so then none may be left out as already selected.
        bool anchored = groups.SelectMany(g => g).Any(r => IsPattern(r.Path) && !IsAbsolute(r.Path) && !r.Path.StartsWith(@"*\", StringComparison.Ordinal) && r.Path.TrimEnd('\\').Contains('\\'));
        foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p.Length))
        {
            var kinds = groups.Select(g => Own(g, path) ?? Inherited(g, path)).ToList();
            var inherited = Inherited(rules, path);
            var kind = kinds.Contains(RuleKind.Include) ? RuleKind.Include : kinds.Contains(RuleKind.Exclude) ? RuleKind.Exclude : RuleKind.Skip;
            if (kind == RuleKind.Include && anchored && groups.Any(g => Own(g, path) == RuleKind.Include)
                || kind != inherited && (kind != RuleKind.Skip || inherited is not null)) rules.Add(new SelectionRule { Path = path, Kind = kind });
        }
        Merge(rules, general);
        // What was ticked against a pattern stays ticked against it.
        foreach (var forced in groups.SelectMany(g => g).Where(r => r.Forced && r.Kind == RuleKind.Include))
        {
            rules.RemoveAll(r => r.Path.Equals(forced.Path, Ignore));
            rules.Add(new SelectionRule { Path = forced.Path, Kind = RuleKind.Include, Forced = true });
        }

        var reaching = new List<string>();
        foreach (var group in groups)
            foreach (var rule in group.Where(r => IsPattern(r.Path) && !Has(general, r.Path)))
            {
                Merge(rules, [rule]);
                // A full path with wildcards only counts below its fixed part.
                string folder = IsAbsolute(rule.Path) ? rule.Path[..Math.Max(0, rule.Path.LastIndexOf('\\', rule.Path.IndexOfAny(['*', '?'])))] : "";
                if (!reaching.Contains(rule.Path) && groups.Any(g => g != group && !Same(g, rule.Path)
                    && Sources(g).Any(s => folder.Length == 0 || s.Equals(folder, Ignore) || IsBelow(s, folder) || IsBelow(folder, s)))) reaching.Add(rule.Path);
            }
        return reaching;
    }

    // ANCHOR CONDENSE: until 0.4.55 lists were combined by writing every pattern out for every folder,
    // "*\bin\" as "C:\a\bin\" and "C:\a\*\bin\". This finds them again and puts one pattern in their place.
    /// <param name="keepUnused">Keeps exclusions of folders that are not selected; a selection list may be meant for a job that selects them.</param>
    /// <returns>The shorter rules, each pattern with the number of entries it stands for, and exclusions that had no effect.</returns>
    public static (List<SelectionRule> Rules, List<(string Pattern, int Count)> Found, List<string> Unused) Condense(IReadOnlyCollection<SelectionRule> rules, bool keepUnused = false)
    {
        static bool Plain(string text) => text.AsSpan().IndexOfAny('*', '?') < 0;
        var excluded = rules.Where(r => r.Kind == RuleKind.Exclude && IsAbsolute(r.Path)).ToList();
        var texts = excluded.Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase), rests = new(StringComparer.OrdinalIgnoreCase);
        foreach (string text in texts)
        {
            int at = text.IndexOf(@"\*\", StringComparison.Ordinal);
            if (at <= 0 || !Plain(text[..at]) || text.Length == at + 3 || !texts.Contains(text[..(at + 1)] + text[(at + 3)..])) continue;
            folders.Add(text[..at]);
            rests.Add(text[(at + 3)..]);
        }
        var starts = rules.Where(r => r.Kind == RuleKind.Include && !IsPattern(r.Path)).Select(r => r.Path.TrimEnd('\\')).ToList();
        // "*.tmp" was written out only once for each folder. Deeper down it belongs to a longer pattern.
        bool IsStart(string folder) => folders.Contains(folder) || starts.Contains(folder, StringComparer.OrdinalIgnoreCase);
        static (string Folder, string Name) Split(string text) => text.LastIndexOf('\\', Math.Max(0, text.TrimEnd('\\').Length - 1)) is > 0 and var at ? (text[..at], text[(at + 1)..]) : ("", text);
        var names = texts.Select(Split).Where(t => t.Name.Length > 1 && t.Name[0] == '*' && t.Name[1] != '\\' && IsStart(t.Folder)).ToList();
        var stars = names.GroupBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1 || g.Any(t => folders.Contains(t.Folder)))
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // "\Claude\cache\" was written out once for each folder: the same rest below several of them, or below one if the pattern is there.
        var present = rules.Where(r => r.Kind == RuleKind.Exclude && IsPattern(r.Path) && !IsAbsolute(r.Path)).Select(r => r.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var below = texts.SelectMany(t => starts.Where(s => IsBelow(t, s)).Select(s => t[(s.Length + 1)..])).GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);

        // What was selected in spite of an exclusion must stay selected.
        var wanted = rules.Where(r => r.Kind == RuleKind.Include && !IsPattern(r.Path) && IsIncluded(rules, r.Path, isFolder: true)).Select(r => r.Path).ToList();
        var allowed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        string? Allowed(string pattern)
        {
            if (!allowed.TryGetValue(pattern, out bool ok))
                allowed[pattern] = ok = !wanted.Any(p => Hits([pattern], starts.Where(s => IsBelow(p, s)).Select(s => s.Length).ToList(), p, isFolder: true));
            return ok ? pattern : null;
        }

        string? Find(string text)
        {
            if (Split(text) is var (folder, name) && stars.Contains(name) && IsStart(folder)) return name;
            foreach (string start in folders)
            {
                if (!IsBelow(text, start)) continue;
                string rest = text[(start.Length + 1)..];
                if (rest.StartsWith(@"*\", StringComparison.Ordinal)) rest = rest[2..];
                if (rests.Contains(rest)) return @"*\" + rest;
            }
            foreach (string start in starts)
            {
                if (!IsBelow(text, start)) continue;
                string rest = text[(start.Length + 1)..];
                if (present.Contains(@"*\" + rest)) return @"*\" + rest;
                if (rest.TrimEnd('\\').Contains('\\') && present.Contains(rest)) return rest;
                if (below.Contains(rest) || present.Contains('\\' + rest)) return '\\' + rest;
            }
            return null;
        }
        string? Pattern(string text) => Find(text) is { } pattern ? Allowed(pattern) : null;
        var replaced = excluded.Select(r => (Rule: r, Pattern: Pattern(r.Path))).Where(r => r.Pattern is not null).ToList();
        var result = rules.Except(replaced.Select(r => r.Rule)).ToList();
        var found = replaced.GroupBy(r => r.Pattern!, StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Count())).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        Merge(result, found.Select(f => new SelectionRule { Path = f.Key, Kind = RuleKind.Exclude }));

        // Left over from a folder that is no longer selected. Without any folder the rules are a general list.
        var unused = keepUnused || starts.Count == 0 ? [] : result.Where(r => r.Kind != RuleKind.Include && IsAbsolute(r.Path) && !Touches(r.Path, rules)).ToList();
        return (result.Except(unused).ToList(), found, unused.Select(r => r.Path).OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase).ToList());
    }

    // The pattern says the same as the full one, for every folder.
    private static bool Generalizes(string pattern, string full) => IsAbsolute(full) && pattern.Length > 1 && pattern[0] == '*'
        && (pattern[1] == '\\' ? full.EndsWith(pattern[1..], Ignore) : !pattern.TrimEnd('\\').Contains('\\') && full.EndsWith('\\' + pattern, Ignore));

    // ANCHOR SELECTION_FILE: a selection as plain text, one entry per line. Without a heading the lines are exclusions.
    public static string ToText(IReadOnlyCollection<SelectionRule> rules)
    {
        var parts = rules.GroupBy(r => r.Forced ? "Forced" : r.Kind.ToString()).OrderBy(g => g.Key == "Forced" ? 9 : (int)g.First().Kind)
            .Select(g => (g.Key, Lines: g.Select(r => r.Path).OrderBy(IsPattern).ThenBy(p => p, StringComparer.CurrentCultureIgnoreCase))).ToList();
        if (parts is [("Exclude", var only)]) return string.Join("\r\n", only) + "\r\n";
        return string.Join("\r\n", parts.Select(p => $"[{p.Key}]\r\n{string.Join("\r\n", p.Lines)}\r\n"));
    }

    /// <summary>With a byte order mark, as UTF-8, or in the old Windows encoding if it is not valid UTF-8.</summary>
    public static string Decode(byte[] file)
    {
        using var reader = new StreamReader(new MemoryStream(file), new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true));
        try { return reader.ReadToEnd(); }
        catch (System.Text.DecoderFallbackException) { return System.Text.Encoding.Latin1.GetString(file); }
    }

    /// <returns>The first line that cannot be used, or null.</returns>
    public static string? FromText(string text, out List<SelectionRule> rules)
    {
        rules = [];
        var all = new List<SelectionRule>();
        var kind = RuleKind.Exclude;
        bool forced = false;
        foreach (string line in text.Split('\n').Select(l => l.Trim()))
        {
            if (line.Equals("[Forced]", Ignore)) { (kind, forced) = (RuleKind.Include, true); continue; }
            if (line.Length > 2 && line[0] == '[' && line[^1] == ']' && Enum.GetNames<RuleKind>().FirstOrDefault(n => n.Equals(line[1..^1], Ignore)) is { } name) { (kind, forced) = (Enum.Parse<RuleKind>(name), false); continue; }
            if (!TryParse(line, kind, out var parsed)) return line;
            foreach (var rule in parsed) rule.Forced = forced;
            all.AddRange(parsed);
        }
        Merge(rules, all);
        return null;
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
