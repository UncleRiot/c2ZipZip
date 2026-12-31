using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using C2ZipZip.Core;
using Forms = System.Windows.Forms;

namespace C2ZipZip;

// ANCHOR TRAY: the window can leave the taskbar for the notification area when it is minimized or closed.
// The icon is there only while the window is hidden. A second start then shows this window again.
public partial class MainWindow
{
    private Forms.NotifyIcon? _tray;
    private EventWaitHandle? _wake;
    private RegisteredWaitHandle? _wakeWait;
    private WindowState _shownState = WindowState.Normal;
    private bool _exit;

    // One name per installation folder.
    public static string WakeName => @"Local\c2ZipZip.tray." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes((Environment.ProcessPath ?? "").ToUpperInvariant())))[..16];

    private void InitializeTray()
    {
        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized) _shownState = WindowState;
            else if (_settings.MinimizeToTray) HideToTray();
        };
        Application.Current.SessionEnding += (_, _) => _exit = true;
        Closed += (_, _) => RemoveTray();
    }

    // Closing to the tray must not reach the handlers that save and stop things.
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exit && _settings.CloseToTray)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        base.OnClosing(e);
    }

    private void ExitApp()
    {
        _exit = true;
        Close();
    }

    private void HideToTray()
    {
        if (_tray is null)
        {
            using var stream = Application.GetResourceStream(new Uri("Resources/App.ico", UriKind.Relative)).Stream;
            _tray = new Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize), Text = L.Text("AppName") };
            _tray.MouseClick += (_, e) =>
            {
                if (e.Button == Forms.MouseButtons.Left) ShowFromTray();
                else if (e.Button == Forms.MouseButtons.Right) ShowTrayMenu();
            };
            _wake = new EventWaitHandle(false, EventResetMode.AutoReset, WakeName);
            _wakeWait = ThreadPool.RegisterWaitForSingleObject(_wake, (_, _) => Dispatcher.BeginInvoke(ShowFromTray), null, Timeout.Infinite, false);
        }
        _tray.Visible = true;
        Hide();
    }

    private void ShowFromTray()
    {
        RemoveTray();
        Show();
        WindowState = _shownState;
        Activate();
    }

    private void RemoveTray()
    {
        _wakeWait?.Unregister(null);
        _wake?.Dispose();
        _tray?.Dispose();
        (_wakeWait, _wake, _tray) = (null, null, null);
    }

    // The menu of the app design; without the foreground it would not close on a click elsewhere.
    private void ShowTrayMenu()
    {
        var open = new MenuItem { Header = L.Text("TrayOpen") };
        open.Click += (_, _) => ShowFromTray();
        var exit = new MenuItem { Header = L.Text("MenuClose") };
        // A question on the way out needs a window to stand on.
        exit.Click += (_, _) => { ShowFromTray(); ExitApp(); };
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        menu.Items.Add(open);
        menu.Items.Add(exit);
        menu.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(menu) is HwndSource source) SetForegroundWindow(source.Handle);
        };
        menu.IsOpen = true;
    }

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint window);
}
