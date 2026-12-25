using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR DIALOG_HELPERS: title bar and message boxes look the same everywhere.
public static class Ui
{
    public static void Prepare(Window dialog) => dialog.SourceInitialized += (_, _) => ThemeManager.ApplyTitleBar(dialog);

    public static void Warn(Window? owner, string text) => new MessageWindow(owner, text, question: false).ShowDialog();

    public static bool Confirm(Window owner, string text) => new MessageWindow(owner, text, question: true).ShowDialog() == true;

    public static string Keep(Stage stage) =>
        L.Text("KeepText", stage.KeepFor, L.Text(stage.KeepFor == 1 ? "Unit" + stage.Unit.ToString().TrimEnd('s') : "Unit" + stage.Unit));

    public static string JobsTitle(int count) => count == 1 ? L.Text("JobsTitleOne") : L.Text("JobsTitle", count);

    public static string Size(long bytes) => Format.Size(bytes);
}
