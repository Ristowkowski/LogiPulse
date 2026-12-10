using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using LogiPulse.Services;
using LogiPulse.ViewModels;
using LogiPulse.Views;

namespace LogiPulse;

public partial class App : Application
{
    private MainWidgetViewModel? _mainVm;
    private MainWidgetWindow? _mainWindow;
    private SettingsWindow? _settingsWindow;
    private DiagnosticsWindow? _diagnosticsWindow;
    private TrayIcon? _trayIcon;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var configService = new ConfigService();
            var audioPlayer = new WindowsAudioPlayer();
            var alertService = new AlertService(audioPlayer);
            var ghubProvider = new GHubBatteryProvider();
            var hidppProvider = new HidppBatteryProvider();
            var mockProvider = new MockBatteryProvider();
            var aggregator = new BatteryAggregatorService(ghubProvider, hidppProvider, mockProvider, alertService);

            _mainVm = new MainWidgetViewModel(configService, aggregator, audioPlayer, alertService);
            _mainWindow = new MainWidgetWindow
            {
                DataContext = _mainVm
            };

            _mainVm.OpenSettingsRequested += ShowSettingsWindow;
            _mainVm.OpenDiagnosticsRequested += ShowDiagnosticsWindow;
            _mainVm.ExitRequested += () => ShutdownApp(desktop);

            desktop.MainWindow = _mainWindow;
            desktop.Exit += (_, _) => Cleanup();

            InitializeTrayIcon(desktop);
            _mainWindow.Show();
            _mainVm.Start();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void InitializeTrayIcon(IClassicDesktopStyleApplicationLifetime desktop)
    {
        if (_mainVm is null)
        {
            return;
        }

        try
        {
            var menu = new NativeMenu();

            var settingsItem = new NativeMenuItem("Einstellungen...");
            settingsItem.Click += (_, _) => ShowSettingsWindow();
            menu.Items.Add(settingsItem);

            var layoutItem = new NativeMenuItem("Layout wechseln (Horizontal / Vertikal)");
            layoutItem.Click += (_, _) => _mainVm.ToggleLayout();
            menu.Items.Add(layoutItem);

            var lockItem = new NativeMenuItem("Position sperren / entsperren");
            lockItem.Click += (_, _) => _mainVm.ToggleLock();
            menu.Items.Add(lockItem);

            var pinItem = new NativeMenuItem("Desktop-Pin / Always-on-Top wechseln");
            pinItem.Click += (_, _) => _mainVm.TogglePinMode();
            menu.Items.Add(pinItem);

            menu.Items.Add(new NativeMenuItemSeparator());

            var demoItem = new NativeMenuItem("Test-Modus (Demo-Geräte) umschalten");
            demoItem.Click += (_, _) => _mainVm.ToggleDemoMode();
            menu.Items.Add(demoItem);

            var diagItem = new NativeMenuItem("Diagnose & Geräte-Log...");
            diagItem.Click += (_, _) => ShowDiagnosticsWindow();
            menu.Items.Add(diagItem);

            menu.Items.Add(new NativeMenuItemSeparator());

            var exitItem = new NativeMenuItem("LogiPulse beenden");
            exitItem.Click += (_, _) => ShutdownApp(desktop);
            menu.Items.Add(exitItem);

            WindowIcon? icon = null;
            using (Stream? stream = AssetLoader.Open(new Uri("avares://LogiPulse/Assets/app_icon.png")))
            {
                if (stream is not null)
                {
                    icon = new WindowIcon(stream);
                }
            }

            _trayIcon = new TrayIcon
            {
                ToolTipText = "LogiPulse – Logitech Akku-Widget",
                Icon = icon,
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) =>
            {
                _mainWindow?.Show();
                _mainWindow?.Activate();
            };

            TrayIcons icons = new() { _trayIcon };
            TrayIcon.SetIcons(this, icons);
        }
        catch
        {
            // Tray icon is best-effort if shell tray isn't available.
        }
    }

    private void ShowSettingsWindow()
    {
        if (_mainVm is null)
        {
            return;
        }

        if (_settingsWindow is not null && _settingsWindow.IsVisible)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_mainVm);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    private void ShowDiagnosticsWindow()
    {
        if (_mainVm is null)
        {
            return;
        }

        if (_diagnosticsWindow is not null && _diagnosticsWindow.IsVisible)
        {
            _diagnosticsWindow.Activate();
            return;
        }

        _diagnosticsWindow = new DiagnosticsWindow(_mainVm);
        _diagnosticsWindow.Closed += (_, _) => _diagnosticsWindow = null;
        _diagnosticsWindow.Show();
    }

    private void ShutdownApp(IClassicDesktopStyleApplicationLifetime desktop)
    {
        Cleanup();
        desktop.Shutdown();
    }

    private void Cleanup()
    {
        if (_trayIcon is not null)
        {
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
            _trayIcon = null;
        }

        _mainVm?.Dispose();
        _mainVm = null;
    }
}
