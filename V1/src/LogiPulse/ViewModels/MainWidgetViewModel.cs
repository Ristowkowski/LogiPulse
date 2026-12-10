using System.Collections.ObjectModel;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using LogiPulse.Models;
using LogiPulse.Services;

namespace LogiPulse.ViewModels;

public sealed class MainWidgetViewModel : ViewModelBase, IDisposable
{
    private readonly ConfigService _configService;
    private readonly BatteryAggregatorService _aggregator;
    private readonly IAudioAlertPlayer _audioPlayer;
    private readonly AlertService _alertService;
    private readonly DispatcherTimer _pollTimer;
    private readonly CancellationTokenSource _cts = new();

    private AppConfig _config;
    private string _primaryStatus = "Initialisiere...";
    private IReadOnlyList<DeviceBatteryState> _allDevices = Array.Empty<DeviceBatteryState>();
    private IReadOnlyList<string> _diagnosticLog = Array.Empty<string>();
    private bool _isPolling;

    public MainWidgetViewModel(
        ConfigService configService,
        BatteryAggregatorService aggregator,
        IAudioAlertPlayer audioPlayer,
        AlertService alertService)
    {
        _configService = configService;
        _aggregator = aggregator;
        _audioPlayer = audioPlayer;
        _alertService = alertService;
        _config = _configService.Load();

        Devices = new ObservableCollection<DeviceCardViewModel>();

        ToggleLayoutCommand = new RelayCommand(ToggleLayout);
        ToggleLockCommand = new RelayCommand(ToggleLock);
        TogglePinModeCommand = new RelayCommand(TogglePinMode);
        ToggleAutostartCommand = new RelayCommand(ToggleAutostart);
        ToggleDemoModeCommand = new RelayCommand(ToggleDemoMode);
        RefreshNowCommand = new RelayCommand(() => _ = PollNowAsync());
        OpenSettingsCommand = new RelayCommand(() => OpenSettingsRequested?.Invoke());
        OpenDiagnosticsCommand = new RelayCommand(() => OpenDiagnosticsRequested?.Invoke());
        ExitCommand = new RelayCommand(() => ExitRequested?.Invoke());

        _pollTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _pollTimer.Tick += (_, _) => _ = PollNowAsync();
    }

    public ObservableCollection<DeviceCardViewModel> Devices { get; }

    public AppConfig Config => _config;
    public BatteryAggregatorService Aggregator => _aggregator;
    public IAudioAlertPlayer AudioPlayer => _audioPlayer;

    public IReadOnlyList<DeviceBatteryState> AllDevices => _allDevices;
    public IReadOnlyList<string> DiagnosticLog => _diagnosticLog;

    public event Action? OpenSettingsRequested;
    public event Action? OpenDiagnosticsRequested;
    public event Action? ExitRequested;
    public event Action? WindowAppearanceChanged;
    public event Action? SnapshotUpdated;

    public RelayCommand ToggleLayoutCommand { get; }
    public RelayCommand ToggleLockCommand { get; }
    public RelayCommand TogglePinModeCommand { get; }
    public RelayCommand ToggleAutostartCommand { get; }
    public RelayCommand ToggleDemoModeCommand { get; }
    public RelayCommand RefreshNowCommand { get; }
    public RelayCommand OpenSettingsCommand { get; }
    public RelayCommand OpenDiagnosticsCommand { get; }
    public RelayCommand ExitCommand { get; }

    public bool HasDevices => Devices.Count > 0;
    public bool ShowEmptyState => Devices.Count == 0;

    public string PrimaryStatus
    {
        get => _primaryStatus;
        private set => SetProperty(ref _primaryStatus, value);
    }

    public Orientation LayoutOrientation => _config.IsVertical ? Orientation.Vertical : Orientation.Horizontal;

    public bool IsVertical => _config.IsVertical;
    public bool IsLocked => _config.IsLocked;
    public bool AlwaysOnTop => _config.AlwaysOnTop;
    public bool UseDemoMode => _config.UseDemoMode;
    public double WidgetOpacity => _config.WidgetOpacity;

    public IBrush ShellBackgroundBrush
    {
        get
        {
            byte alpha = (byte)Math.Clamp((int)Math.Round(_config.WidgetOpacity * 235), 75, 245);
            return new SolidColorBrush(Color.FromArgb(alpha, 11, 14, 23));
        }
    }

    public string LayoutMenuHeader => _config.IsVertical
        ? "Layout: Horizontal wechseln"
        : "Layout: Vertikal wechseln";

    public string LockMenuHeader => _config.IsLocked
        ? "Position entsperren"
        : "Position sperren";

    public string PinMenuHeader => _config.AlwaysOnTop
        ? "Auf Desktop anpinnen (unter Fenstern)"
        : "Immer im Vordergrund (Always-on-Top)";

    public string AutostartMenuHeader => _config.StartWithWindows
        ? "✓ Autostart mit Windows (aktiv)"
        : "Autostart mit Windows aktivieren";

    public string DemoMenuHeader => _config.UseDemoMode
        ? "Test-Modus beenden (Live-Geräte)"
        : "Test-Modus aktivieren (Demo-Geräte)";

    public void Start()
    {
        if (OperatingSystem.IsWindows())
        {
            // Keep config in sync with real Windows startup registry and refresh path if .exe was moved.
            if (_config.StartWithWindows)
            {
                WindowsDesktopHelper.SetAutostart(true);
            }
            else if (WindowsDesktopHelper.IsAutostartEnabled())
            {
                _config.StartWithWindows = true;
                _configService.Save(_config);
                OnPropertyChanged(nameof(AutostartMenuHeader));
            }
        }

        _pollTimer.Start();
        _ = PollNowAsync();
    }

    public async Task PollNowAsync()
    {
        if (_isPolling)
        {
            return;
        }

        _isPolling = true;
        try
        {
            AggregatedPollSnapshot snapshot = await _aggregator.PollAsync(_config, _cts.Token);
            await Dispatcher.UIThread.InvokeAsync(() => ApplySnapshot(snapshot));
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        catch (Exception ex)
        {
            await Dispatcher.UIThread.InvokeAsync(() => PrimaryStatus = $"Fehler: {ex.Message}");
        }
        finally
        {
            _isPolling = false;
        }
    }

    public void SaveWindowPosition(double x, double y)
    {
        _config.WindowX = x;
        _config.WindowY = y;
        _configService.Save(_config);
    }

    public void ApplyConfigChanges(AppConfig updated)
    {
        updated.ClampValues();
        bool thresholdChanged = _config.CriticalThresholdPercent != updated.CriticalThresholdPercent;

        _config = updated;
        _configService.Save(_config);

        // Always sync Windows startup entry on save so moving the .exe keeps autostart valid.
        if (OperatingSystem.IsWindows())
        {
            WindowsDesktopHelper.SetAutostart(_config.StartWithWindows);
        }

        if (thresholdChanged)
        {
            _alertService.ResetAll();
        }

        NotifyConfigProperties();
        WindowAppearanceChanged?.Invoke();
        _ = PollNowAsync();
    }

    public void ToggleLayout()
    {
        _config.IsVertical = !_config.IsVertical;
        _configService.Save(_config);
        NotifyConfigProperties();
    }

    public void ToggleLock()
    {
        _config.IsLocked = !_config.IsLocked;
        _configService.Save(_config);
        NotifyConfigProperties();
    }

    public void TogglePinMode()
    {
        _config.AlwaysOnTop = !_config.AlwaysOnTop;
        _configService.Save(_config);
        NotifyConfigProperties();
        WindowAppearanceChanged?.Invoke();
    }

    public void ToggleAutostart()
    {
        _config.StartWithWindows = !_config.StartWithWindows;
        if (OperatingSystem.IsWindows())
        {
            WindowsDesktopHelper.SetAutostart(_config.StartWithWindows);
        }

        _configService.Save(_config);
        NotifyConfigProperties();
    }

    public void ToggleDemoMode()
    {
        _config.UseDemoMode = !_config.UseDemoMode;
        _configService.Save(_config);
        _alertService.ResetAll();
        NotifyConfigProperties();
        _ = PollNowAsync();
    }

    public void TestAudioAlert(string? customPathOverride = null)
    {
        _audioPlayer.PlayAlert(customPathOverride ?? _config.CustomSoundPath);
    }

    private void ApplySnapshot(AggregatedPollSnapshot snapshot)
    {
        _allDevices = snapshot.AllDevices;
        _diagnosticLog = snapshot.DiagnosticLog;
        PrimaryStatus = snapshot.PrimaryStatus;

        var incomingById = snapshot.VisibleDevices.ToDictionary(d => d.Id, StringComparer.OrdinalIgnoreCase);

        // Remove disappeared devices cleanly.
        for (int i = Devices.Count - 1; i >= 0; i--)
        {
            if (!incomingById.ContainsKey(Devices[i].Id))
            {
                Devices.RemoveAt(i);
            }
        }

        // Update existing cards in-place (preserves smooth animations) or insert new ones in order.
        for (int targetIdx = 0; targetIdx < snapshot.VisibleDevices.Count; targetIdx++)
        {
            DeviceBatteryState incoming = snapshot.VisibleDevices[targetIdx];
            int existingIdx = -1;
            for (int j = 0; j < Devices.Count; j++)
            {
                if (Devices[j].Id.Equals(incoming.Id, StringComparison.OrdinalIgnoreCase))
                {
                    existingIdx = j;
                    break;
                }
            }

            if (existingIdx >= 0)
            {
                Devices[existingIdx].UpdateFrom(incoming, _config.CriticalThresholdPercent);
                if (existingIdx != targetIdx)
                {
                    Devices.Move(existingIdx, targetIdx);
                }
            }
            else
            {
                Devices.Insert(targetIdx, new DeviceCardViewModel(incoming, _config.CriticalThresholdPercent));
            }
        }

        OnPropertyChanged(nameof(HasDevices));
        OnPropertyChanged(nameof(ShowEmptyState));
        SnapshotUpdated?.Invoke();
    }

    private void NotifyConfigProperties()
    {
        OnPropertyChanged(nameof(LayoutOrientation));
        OnPropertyChanged(nameof(IsVertical));
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(AlwaysOnTop));
        OnPropertyChanged(nameof(UseDemoMode));
        OnPropertyChanged(nameof(WidgetOpacity));
        OnPropertyChanged(nameof(ShellBackgroundBrush));
        OnPropertyChanged(nameof(LayoutMenuHeader));
        OnPropertyChanged(nameof(LockMenuHeader));
        OnPropertyChanged(nameof(PinMenuHeader));
        OnPropertyChanged(nameof(AutostartMenuHeader));
        OnPropertyChanged(nameof(DemoMenuHeader));
    }

    public void Dispose()
    {
        _pollTimer.Stop();
        _cts.Cancel();
        _cts.Dispose();
    }
}
