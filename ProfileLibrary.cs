using System.Text;
using System.Windows;
using Microsoft.Win32;
using C2ZipZip.Core;

namespace C2ZipZip;

/// <summary>The stored selection lists. Changes are saved at once, independent of the job being edited.</summary>
public sealed record ProfileLibrary(List<SelectionProfile> Items, IReadOnlyList<JobDefinition> Jobs, Action Save)
{
    // ANCHOR SELECTION_PROFILES: the rules of the lists are copied; the job does not follow later changes.
    /// <summary>Lets the user tick lists and adds them to the rules.</summary>
    public bool AddTo(List<SelectionRule> rules, Window owner)
    {
        var dialog = new ProfilesWindow(this, pick: true) { Owner = owner };
        if (dialog.ShowDialog() != true || dialog.Ticked.Count == 0) return false;
        var reaching = Selection.Combine(rules, dialog.Ticked.Select(p => p.Rules));
        if (reaching.Count > 0) Ui.Warn(owner, L.Text("ListsReach", string.Join('\n', reaching.Take(15)) + (reaching.Count > 15 ? "\n…" : "")));
        return true;
    }

    // ANCHOR SELECTION_EXPORT: the only place that writes and reads selections as text files.
    public static void Export(Window owner, string name, IReadOnlyCollection<SelectionRule> rules)
    {
        string file = string.Join("_", name.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        var dialog = new SaveFileDialog { FileName = file.Length > 0 ? file : L.Text("Profile"), Filter = L.Text("TextFiles") + "|*.txt", DefaultExt = "txt" };
        if (dialog.ShowDialog(owner) != true) return;
        try { File.WriteAllText(dialog.FileName, Selection.ToText(rules), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(owner, L.Text("SaveFailed", ex.Message)); }
    }

    /// <summary>Null if cancelled or not usable; the user has been told.</summary>
    public static (string Name, List<SelectionRule> Rules)? Import(Window owner)
    {
        var dialog = new OpenFileDialog { Filter = L.Text("TextFiles") + "|*.txt|" + L.Text("AllFiles") + "|*.*" };
        if (dialog.ShowDialog(owner) != true) return null;
        string text;
        try { text = Selection.Decode(File.ReadAllBytes(dialog.FileName)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Ui.Warn(owner, ex.Message); return null; }
        string? wrong = Selection.FromText(text, out var rules);
        if (wrong is not null) Ui.Warn(owner, L.Text("ErrorImportLine", wrong));
        else if (rules.Count == 0) Ui.Warn(owner, L.Text("ErrorProfileEmpty"));
        else return (Path.GetFileNameWithoutExtension(dialog.FileName), rules);
        return null;
    }

    public bool NameUsed(string name, Guid except) => Items.Any(p => p.Id != except && p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
}
