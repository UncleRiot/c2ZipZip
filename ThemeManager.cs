using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using C2ZipZip.Core;

namespace C2ZipZip;

// ANCHOR THEME_SWITCH: the only place that selects a design. Colors live in Themes\Dark.xaml and Light.xaml.
public static class ThemeManager
{
    private static bool _dark = true;

    public static void Apply(string design)
    {
        _dark = design != AppSettings.Light;
        var app = Application.Current;
#pragma warning disable WPF0001 // Native Fluent theme for menus, combo boxes and scroll bars.
        app.ThemeMode = _dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        var colors = new ResourceDictionary { Source = new Uri($"Themes/{(_dark ? "Dark" : "Light")}.xaml", UriKind.Relative) };
        var dictionaries = app.Resources.MergedDictionaries;
        var old = dictionaries.FirstOrDefault(d => d.Contains("IsColorDictionary"));
        if (old is null) dictionaries.Add(colors);
        else dictionaries[dictionaries.IndexOf(old)] = colors;
        foreach (Window window in app.Windows) ApplyTitleBar(window);
    }

    public static void ApplyTitleBar(Window window)
    {
        nint handle = new WindowInteropHelper(window).Handle;
        if (handle == 0) return;
        int value = _dark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref value, sizeof(int));
        // Fixed caption color (Windows 11), so the Windows accent color does not override the design.
        var color = ((SolidColorBrush)Application.Current.FindResource("CaptionBrush")).Color;
        int colorRef = color.R | color.G << 8 | color.B << 16;
        _ = DwmSetWindowAttribute(handle, 35 /* DWMWA_CAPTION_COLOR */, ref colorRef, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
