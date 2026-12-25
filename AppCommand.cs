using System.Windows.Input;
using System.Windows.Media;

namespace C2ZipZip;

// ANCHOR APP_COMMANDS: one definition per command; ribbon and context menu are built from the
// same objects, so both offer the same entries with the same enabled state.
public sealed class AppCommand(string textKey, string iconKey, Action? execute = null, Func<bool>? canExecute = null) : ICommand
{
    public string TextKey => textKey;
    public ImageSource Icon => (ImageSource)System.Windows.Application.Current.FindResource(iconKey);
    // Commands without an action are not implemented yet and stay greyed out.
    public bool CanExecute(object? parameter) => execute is not null && (canExecute?.Invoke() ?? true);
    public void Execute(object? parameter) => execute?.Invoke();
    public event EventHandler? CanExecuteChanged;
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed record RibbonGroup(string CaptionKey, IReadOnlyList<AppCommand> Commands);
