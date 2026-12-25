namespace C2ZipZip.Core;

/// <summary>One line of the source overview. <see cref="Open"/>: something selected lies below.</summary>
public sealed record OverviewNode(string Name, string Path, NodeState State, bool Open, IReadOnlyList<OverviewNode> Children);

// ANCHOR SELECTION_OVERVIEW: only the folders a job has rules for, as a tree. A chain of folders
// without a rule of its own and without a branch stands on one line.
public static class SelectionOverview
{
    private sealed class Folder
    {
        public readonly SortedDictionary<string, Folder> Folders = new(StringComparer.CurrentCultureIgnoreCase);
        public string Path = "";
        public RuleKind? Rule;
    }

    public static List<OverviewNode> Build(IReadOnlyCollection<SelectionRule> rules)
    {
        var top = new Folder();
        foreach (var rule in rules.Where(r => !Selection.IsPattern(r.Path)))
        {
            var folder = top;
            foreach (var (name, path) in Steps(rule.Path))
            {
                if (!folder.Folders.TryGetValue(name, out var next)) folder.Folders.Add(name, next = new Folder { Path = path });
                folder = next;
            }
            folder.Rule = rule.Kind;
        }
        return Nodes(top, rules);
    }

    // "D:\a\b" -> "D:", "a", "b"; a share "\\server\name" is one step.
    private static IEnumerable<(string Name, string Path)> Steps(string path)
    {
        string root = System.IO.Path.GetPathRoot(path) ?? "";
        if (root.Length == 0) yield break;
        yield return (root.TrimEnd('\\'), root);
        string current = root.TrimEnd('\\');
        foreach (string part in path[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            current += '\\' + part;
            yield return (part, current);
        }
    }

    private static List<OverviewNode> Nodes(Folder parent, IReadOnlyCollection<SelectionRule> rules)
    {
        var nodes = new List<OverviewNode>();
        foreach (var (name, start) in parent.Folders)
        {
            var folder = start;
            string label = name;
            while (folder.Rule is null && folder.Folders.Count == 1)
            {
                var (below, next) = folder.Folders.First();
                label += '\\' + below;
                folder = next;
            }
            var children = Nodes(folder, rules);
            bool open = children.Any(c => c.Open || c.State == NodeState.Checked);
            nodes.Add(new(label, folder.Path, Selection.State(rules, folder.Path), open, children));
        }
        return nodes;
    }
}