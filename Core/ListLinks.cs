using System.Text.Json.Serialization;

namespace C2ZipZip.Core;

// ANCHOR LINKED_LISTS: the patterns of a linked selection list count in the job as the list is now.
// Sources and fixed paths are never linked; they belong to the job.
public sealed class ListLinks
{
    public List<Guid> Linked { get; set; } = [];
    /// <summary>Patterns of linked lists that this job does not use.</summary>
    public List<string> Off { get; set; } = [];

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    public static bool IsShared(SelectionRule rule) => rule.Kind != RuleKind.Include && Selection.IsPattern(rule.Path);

    /// <summary>Every pattern that comes from a linked list, with its list; also the switched off ones.</summary>
    public IEnumerable<(SelectionProfile List, SelectionRule Rule)> Patterns(IEnumerable<SelectionProfile> lists) =>
        lists.Where(l => Linked.Contains(l.Id)).OrderBy(l => l.Name, StringComparer.CurrentCultureIgnoreCase)
            .SelectMany(l => l.Rules.Where(IsShared).Select(r => (l, r)));

    public bool IsOff(string pattern) => Off.Any(p => Same(p, pattern));

    /// <summary>What the lists add to the own rules.</summary>
    public List<SelectionRule> Shared(IEnumerable<SelectionProfile> lists, IReadOnlyCollection<SelectionRule> own) =>
        Patterns(lists).Select(p => p.Rule).Where(r => !IsOff(r.Path) && !own.Any(o => Same(o.Path, r.Path)))
            .DistinctBy(r => r.Path, StringComparer.OrdinalIgnoreCase).ToList();

    public ListLinks Copy() => new() { Linked = [.. Linked], Off = [.. Off] };
}

public sealed partial class JobDefinition
{
    public ListLinks Lists { get; set; } = new();
    /// <summary>Filled from the lists when the data is read or saved, see Resolve.</summary>
    // Stored, so a copy of the job (as handed to the runner) keeps it.
    [JsonInclude]
    public List<SelectionRule> Shared { get; private set; } = [];
    /// <summary>What counts for a backup: the own rules and the patterns of the linked lists.</summary>
    [JsonIgnore]
    public IReadOnlyList<SelectionRule> EffectiveRules => Shared.Count == 0 ? Rules : [.. Rules, .. Shared];
    public void Resolve(IEnumerable<SelectionProfile> lists) => Shared = Lists.Shared(lists, Rules);
}
