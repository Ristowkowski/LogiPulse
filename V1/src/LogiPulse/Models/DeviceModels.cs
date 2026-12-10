using System.Text.Json.Serialization;

namespace LogiPulse.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DeviceKind
{
    Mouse,
    Keyboard,
    Headset,
    Gamepad,
    Other
}

public sealed record DeviceBatteryState
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string Model { get; init; } = string.Empty;
    public DeviceKind Kind { get; init; } = DeviceKind.Other;
    public int BatteryPercent { get; init; }
    public bool IsCharging { get; init; }
    public bool IsOnline { get; init; } = true;
    public string Source { get; init; } = "Unknown";
    public DateTimeOffset LastUpdated { get; init; } = DateTimeOffset.UtcNow;

    public string DisplayName => !string.IsNullOrWhiteSpace(Name)
        ? Name
        : !string.IsNullOrWhiteSpace(Model)
            ? Model
            : Kind.ToString();
}

public sealed class AppConfig
{
    public double? WindowX { get; set; }
    public double? WindowY { get; set; }
    public bool IsLocked { get; set; }
    public bool IsVertical { get; set; }
    public bool AlwaysOnTop { get; set; }
    public int CriticalThresholdPercent { get; set; } = 10;
    public bool AudioAlertEnabled { get; set; } = true;
    public bool RepeatAlertEnabled { get; set; } = true;
    public int RepeatAlertMinutes { get; set; } = 10;
    public string? CustomSoundPath { get; set; }
    public double WidgetOpacity { get; set; } = 0.90;
    public bool StartWithWindows { get; set; }
    public bool UseDemoMode { get; set; }
    public bool AlwaysCombineHidppWithGHub { get; set; }
    public List<string> HiddenDeviceIds { get; set; } = new();

    public void ClampValues()
    {
        CriticalThresholdPercent = Math.Clamp(CriticalThresholdPercent, 5, 50);
        RepeatAlertMinutes = Math.Clamp(RepeatAlertMinutes, 1, 120);
        WidgetOpacity = Math.Clamp(WidgetOpacity, 0.25, 1.0);
        HiddenDeviceIds ??= new List<string>();
    }
}

public enum BatterySeverity
{
    Offline,
    Charging,
    Critical,
    Low,
    Medium,
    High
}

public static class BatteryVisualPalette
{
    public const string NeonGreen = "#00FF9C";
    public const string NeonCyan = "#00E5FF";
    public const string NeonYellow = "#FFD000";
    public const string NeonOrange = "#FF6B00";
    public const string NeonRed = "#FF1744";
    public const string OfflineGray = "#64748B";

    public static BatterySeverity GetSeverity(int percent, bool isCharging, bool isOnline, int criticalThreshold)
    {
        if (!isOnline)
        {
            return BatterySeverity.Offline;
        }

        if (isCharging)
        {
            return BatterySeverity.Charging;
        }

        int threshold = Math.Clamp(criticalThreshold, 5, 50);
        if (percent <= threshold)
        {
            return BatterySeverity.Critical;
        }

        if (percent < 30)
        {
            return BatterySeverity.Low;
        }

        if (percent < 60)
        {
            return BatterySeverity.Medium;
        }

        return BatterySeverity.High;
    }

    public static string GetHexColor(int percent, bool isCharging, bool isOnline, int criticalThreshold)
    {
        return GetSeverity(percent, isCharging, isOnline, criticalThreshold) switch
        {
            BatterySeverity.Offline => OfflineGray,
            BatterySeverity.Charging => NeonCyan,
            BatterySeverity.Critical => NeonRed,
            BatterySeverity.Low => NeonOrange,
            BatterySeverity.Medium => NeonYellow,
            BatterySeverity.High => NeonGreen,
            _ => NeonGreen
        };
    }
}
