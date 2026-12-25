using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>The stored profiles. Changes are saved at once, independent of the job being edited.</summary>
public sealed record ProfileLibrary(List<SelectionProfile> Items, Action Save)
{
    public bool NameUsed(string name, Guid except) => Items.Any(p => p.Id != except && p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
}
