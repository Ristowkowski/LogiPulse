using Avalonia.Media;
using LogiPulse.Models;
using LogiPulse.Views;

namespace LogiPulse.ViewModels;

public sealed class DeviceCardViewModel : ViewModelBase
{
    private const double MaxBarWidth = 114.0;

    private string _displayName = string.Empty;
    private DeviceKind _kind = DeviceKind.Other;
    private int _batteryPercent;
    private bool _isCharging;
    private bool _isOnline = true;
    private string _source = string.Empty;
    private int _criticalThreshold = 10;

    public DeviceCardViewModel(DeviceBatteryState state, int criticalThreshold)
    {
        Id = state.Id;
        UpdateFrom(state, criticalThreshold);
    }

    public string Id { get; }

    public string DisplayName
    {
        get => _displayName;
        private set => SetProperty(ref _displayName, value);
    }

    public DeviceKind Kind
    {
        get => _kind;
        private set
        {
            if (SetProperty(ref _kind, value))
            {
                OnPropertyChanged(nameof(DeviceIconGeometry));
                OnPropertyChanged(nameof(KindLabel));
            }
        }
    }

    public int BatteryPercent
    {
        get => _batteryPercent;
        private set => SetProperty(ref _batteryPercent, value);
    }

    public bool IsCharging
    {
        get => _isCharging;
        private set => SetProperty(ref _isCharging, value);
    }

    public bool IsOnline
    {
        get => _isOnline;
        private set => SetProperty(ref _isOnline, value);
    }

    public string Source
    {
        get => _source;
        private set => SetProperty(ref _source, value);
    }

    public Geometry DeviceIconGeometry => DeviceIconPaths.GetGeometry(Kind);

    public string KindLabel => Kind switch
    {
        DeviceKind.Mouse => "MAUS",
        DeviceKind.Keyboard => "TASTATUR",
        DeviceKind.Headset => "HEADSET",
        DeviceKind.Gamepad => "GAMEPAD",
        _ => "GERÄT"
    };

    public string PercentText => IsOnline ? $"{BatteryPercent}%" : "OFF";

    public bool IsCritical => IsOnline && !IsCharging && BatteryPercent <= _criticalThreshold;

    public bool ShowStatusBadge => !IsOnline || IsCharging || IsCritical;

    public string StatusBadgeText => !IsOnline
        ? "OFFLINE"
        : IsCharging
            ? "LÄDT"
            : IsCritical
                ? "KRITISCH"
                : string.Empty;

    public string AccentHex => BatteryVisualPalette.GetHexColor(BatteryPercent, IsCharging, IsOnline, _criticalThreshold);

    public IBrush AccentBrush => new SolidColorBrush(Color.Parse(AccentHex));

    public IBrush CardBorderBrush
    {
        get
        {
            Color c = Color.Parse(AccentHex);
            byte alpha = IsCritical ? (byte)230 : IsCharging ? (byte)190 : (byte)95;
            return new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
        }
    }

    public BoxShadows CardGlowShadow
    {
        get
        {
            Color c = Color.Parse(AccentHex);
            if (IsCritical)
            {
                return new BoxShadows(new BoxShadow
                {
                    Blur = 18,
                    Spread = 1,
                    Color = Color.FromArgb(165, c.R, c.G, c.B)
                });
            }

            if (IsCharging)
            {
                return new BoxShadows(new BoxShadow
                {
                    Blur = 14,
                    Spread = 0,
                    Color = Color.FromArgb(120, c.R, c.G, c.B)
                });
            }

            return new BoxShadows(new BoxShadow
            {
                Blur = 8,
                Spread = 0,
                Color = Color.FromArgb(45, c.R, c.G, c.B)
            });
        }
    }

    public double BarFillWidth => IsOnline
        ? Math.Max(4.0, MaxBarWidth * (Math.Clamp(BatteryPercent, 0, 100) / 100.0))
        : 0.0;

    public double CardOpacity => IsOnline ? 1.0 : 0.55;

    public void UpdateFrom(DeviceBatteryState state, int criticalThreshold)
    {
        _criticalThreshold = Math.Clamp(criticalThreshold, 5, 50);
        DisplayName = state.DisplayName;
        Kind = state.Kind;
        BatteryPercent = Math.Clamp(state.BatteryPercent, 0, 100);
        IsCharging = state.IsCharging;
        IsOnline = state.IsOnline;
        Source = state.Source;

        OnPropertyChanged(nameof(PercentText));
        OnPropertyChanged(nameof(IsCritical));
        OnPropertyChanged(nameof(ShowStatusBadge));
        OnPropertyChanged(nameof(StatusBadgeText));
        OnPropertyChanged(nameof(AccentHex));
        OnPropertyChanged(nameof(AccentBrush));
        OnPropertyChanged(nameof(CardBorderBrush));
        OnPropertyChanged(nameof(CardGlowShadow));
        OnPropertyChanged(nameof(BarFillWidth));
        OnPropertyChanged(nameof(CardOpacity));
    }
}
