using System.Windows;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR WINDOW_PLACEMENT: a window comes back where and as large as it was closed.
public static class WindowPlacement
{
    private static AppSettings _settings = new();
    private static Action _save = () => { };

    public static void Use(AppSettings settings, Action save) => (_settings, _save) = (settings, save);

    public static void Track(Window window, string key)
    {
        if (_settings.Windows.TryGetValue(key, out var saved))
        {
            var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            window.Width = Math.Min(saved.Width, screens.Width);
            window.Height = Math.Min(saved.Height, screens.Height);
            // A screen may be gone; then the window stays centred on its owner.
            if (screens.Contains(new Point(saved.Left + 60, saved.Top + 15)))
            {
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = saved.Left;
                window.Top = saved.Top;
            }
            if (saved.Maximized) window.WindowState = WindowState.Maximized;
        }
        window.Closing += (_, _) =>
        {
            if (ColumnLayout.Frozen) return;
            var bounds = window.WindowState == WindowState.Normal ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight) : window.RestoreBounds;
            if (bounds.IsEmpty) return;
            _settings.Windows[key] = new WindowBounds
            {
                Left = bounds.Left, Top = bounds.Top, Width = bounds.Width, Height = bounds.Height,
                Maximized = window.WindowState == WindowState.Maximized,
            };
            _save();
        };
    }
}
