using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using LogiPulse.Services;
using LogiPulse.ViewModels;

namespace LogiPulse.Views;

public partial class MainWidgetWindow : Window
{
    private bool _isDragging;

    public MainWidgetWindow()
    {
        InitializeComponent();
        Opened += OnWindowOpened;
        Activated += OnWindowActivated;
    }

    private MainWidgetViewModel? Vm => DataContext as MainWidgetViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Vm is not null)
        {
            Vm.WindowAppearanceChanged += ApplyWindowMode;
        }
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        RestoreSavedPosition();
        ApplyWindowMode();
    }

    private void OnWindowActivated(object? sender, EventArgs e)
    {
        // Keep the widget pinned behind normal windows when desktop-pin mode is active.
        if (Vm is not null && !Vm.AlwaysOnTop)
        {
            IntPtr hwnd = GetWin32Handle();
            WindowsDesktopHelper.ApplyZOrder(hwnd, alwaysOnTop: false);
        }
    }

    public void ApplyWindowMode()
    {
        if (Vm is null)
        {
            return;
        }

        Topmost = Vm.AlwaysOnTop;
        IntPtr hwnd = GetWin32Handle();
        WindowsDesktopHelper.ApplyToolWindowStyle(hwnd);
        WindowsDesktopHelper.ApplyZOrder(hwnd, Vm.AlwaysOnTop);
    }

    private void RestoreSavedPosition()
    {
        if (Vm is null)
        {
            return;
        }

        if (Vm.Config.WindowX.HasValue && Vm.Config.WindowY.HasValue)
        {
            int targetX = (int)Math.Round(Vm.Config.WindowX.Value);
            int targetY = (int)Math.Round(Vm.Config.WindowY.Value);

            if (IsWithinAnyScreen(targetX, targetY))
            {
                Position = new PixelPoint(targetX, targetY);
                return;
            }
        }

        // Default placement: top-right area of primary screen.
        Screen? primary = Screens.Primary ?? Screens.All.FirstOrDefault();
        if (primary is not null)
        {
            PixelRect area = primary.WorkingArea;
            int x = Math.Max(area.X + 20, area.Right - 520);
            int y = area.Y + 32;
            Position = new PixelPoint(x, y);
        }
    }

    private bool IsWithinAnyScreen(int x, int y)
    {
        foreach (Screen screen in Screens.All)
        {
            PixelRect bounds = screen.Bounds;
            if (x >= bounds.X - 80 && x <= bounds.Right - 40 &&
                y >= bounds.Y - 40 && y <= bounds.Bottom - 40)
            {
                return true;
            }
        }

        return false;
    }

    private void OnWidgetPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Vm is null || Vm.IsLocked)
        {
            return;
        }

        PointerPoint point = e.GetCurrentPoint(this);
        if (point.Properties.IsLeftButtonPressed)
        {
            _isDragging = true;
            BeginMoveDrag(e);
            // Persist immediately after native move drag returns.
            _isDragging = false;
            Vm.SaveWindowPosition(Position.X, Position.Y);
        }
    }

    private void OnWidgetPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_isDragging && Vm is not null)
        {
            _isDragging = false;
            Vm.SaveWindowPosition(Position.X, Position.Y);
        }
    }

    private IntPtr GetWin32Handle()
    {
        return TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
    }
}
