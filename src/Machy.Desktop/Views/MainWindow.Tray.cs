using Machy.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;

namespace Machy.Desktop.Views;

public partial class MainWindow
{
    private TrayIcon? _tray;

    private bool _exiting;

    internal static (double Width, double Height, PixelPoint Origin) Placement(PixelRect workArea, double scale)
    {
        // Avalonia sizes windows in logical units but positions them in desktop pixels.
        var width = Math.Min(1445, workArea.Width / scale * .9);
        var height = Math.Min(874, workArea.Height / scale * .9);
        return (width, height, new PixelPoint(
            workArea.X + (int)Math.Round((workArea.Width - width * scale) / 2),
            workArea.Y + (int)Math.Round((workArea.Height - height * scale) / 2)));
    }

    internal void ConfigureDesktop()
    {
        // Request foreground once, when the main HWND exists. A delayed activation
        // after the startup animation could steal focus back after an Alt+Tab.
        ShowActivated = true;
        Opened += ActivateFirstWindow;
        void ActivateFirstWindow(object? sender, EventArgs args)
        {
            Opened -= ActivateFirstWindow;
            if (WindowState != WindowState.Minimized) ActivateLauncher();
        }

        if (Screens.Primary is { } screen)
        {
            var (width, height, origin) = Placement(screen.WorkingArea, screen.Scaling);
            WindowStartupLocation = WindowStartupLocation.Manual;
            MinWidth = Math.Min(MinWidth, width);
            MinHeight = Math.Min(MinHeight, height);
            Width = width;
            Height = height;
            Position = origin;
        }
        Closing += (_, e) =>
        {
            if (_exiting || !_model.CloseToTray || e.CloseReason != WindowCloseReason.WindowClosing) return;
            UpdateTray(hiding: true);
            if (_tray == null) return;
            e.Cancel = true;
            Hide();
        };
    }

    private void UpdateTray(bool hiding = false)
    {
        if (!OperatingSystem.IsWindows()) return;
        if (!_model.Tray && !hiding)
        {
            _tray?.Dispose();
            _tray = null;
            return;
        }
        if (_tray != null) return;
        var menu = new NativeMenu();
        Add("Open Machy", ShowWindow);
        Add("Edit desktop HUD", Desktops.Edit);
        Add("Quick Play", () => Go(Section.QuickPlay));
        Add("Profiles", () => Go(Section.Profiles));
        Add("Reopen last game", () =>
        {
            ShowWindow();
            if (!_model.AwaitingLaunch) _model.RejoinCommand.Execute(null);
        });
        Add("Advanced", () => Go(Section.Bootstrapper));
        menu.Items.Add(new NativeMenuItemSeparator());
        Add("Exit Machy", () => { _exiting = true; Close(); });
        _tray = new TrayIcon { Icon = Icon, ToolTipText = "Machy", Menu = menu, IsVisible = true };
        _tray.Clicked += (_, _) => ShowWindow();

        void Add(string text, Action run) => menu.Items.Add(new NativeMenuItem { Header = text, Command = new RelayCommand(run) });
        void Go(Section page)
        {
            ShowWindow();
            if (!_model.AwaitingLaunch) _model.NavigateCommand.Execute(page);
        }
    }

    internal void ShowWindow()
    {
        if (_lifetime.IsCancellationRequested) return;
        Desktops.EndEdit();
        if (!IsVisible)
        {
            Show();
            UpdateTray();
            ScheduleThumbnails();
        }
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        ActivateLauncher();
    }

    private void ActivateLauncher()
    {
        Activate();
        if (FocusManager?.GetFocusedElement() == null) Focus();
    }
}
