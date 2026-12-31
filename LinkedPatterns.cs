using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR LINKED_REMOVE: a pattern of a linked list is taken away here only, or in the list for all jobs.
public static class LinkedPatterns
{
    /// <returns>False if no linked list has the pattern or the user cancelled.</returns>
    public static bool Remove(Window owner, ProfileLibrary library, ListLinks links, string pattern)
    {
        var lists = links.Patterns(library.Items).Where(p => p.Rule.Path.Equals(pattern, StringComparison.OrdinalIgnoreCase)).Select(p => p.List).Distinct().ToList();
        if (lists.Count == 0) return false;
        bool? here = MessageWindow.Choose(owner, L.Text("AskShared", pattern, string.Join(", ", lists.Select(l => l.Name))), L.Text("SharedThisJob"), L.Text("SharedAll"));
        if (here is null) return false;
        if (here == true) links.Off.Add(pattern);
        else
        {
            foreach (var list in lists) list.Rules.RemoveAll(r => ListLinks.IsShared(r) && r.Path.Equals(pattern, StringComparison.OrdinalIgnoreCase));
            library.Save();
        }
        return true;
    }
}
