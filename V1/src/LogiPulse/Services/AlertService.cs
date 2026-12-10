using LogiPulse.Models;

namespace LogiPulse.Services;

public interface IAudioAlertPlayer
{
    void PlayAlert(string? customSoundPath);
}

public sealed class AlertService
{
    private readonly IAudioAlertPlayer _audioPlayer;
    private readonly Dictionary<string, DateTimeOffset> _lastAlertUtcByDevice = new(StringComparer.OrdinalIgnoreCase);

    public AlertService(IAudioAlertPlayer audioPlayer)
    {
        _audioPlayer = audioPlayer;
    }

    public event Action<DeviceBatteryState>? AlertTriggered;

    /// <summary>
    /// Evaluates devices against the configured critical threshold and triggers audio notifications
    /// once on crossing the threshold, and optionally again after the configured repeat cooldown.
    /// </summary>
    public IReadOnlyList<DeviceBatteryState> Evaluate(
        IEnumerable<DeviceBatteryState> devices,
        AppConfig config,
        DateTimeOffset? nowOverride = null)
    {
        var triggered = new List<DeviceBatteryState>();
        if (!config.AudioAlertEnabled)
        {
            return triggered;
        }

        DateTimeOffset now = nowOverride ?? DateTimeOffset.UtcNow;
        int threshold = Math.Clamp(config.CriticalThresholdPercent, 5, 50);
        int hysteresisReset = Math.Min(100, threshold + 2);
        TimeSpan repeatCooldown = TimeSpan.FromMinutes(Math.Clamp(config.RepeatAlertMinutes, 1, 120));

        bool playedSoundThisCycle = false;

        foreach (DeviceBatteryState device in devices)
        {
            if (!device.IsOnline || device.IsCharging || device.BatteryPercent > hysteresisReset)
            {
                _lastAlertUtcByDevice.Remove(device.Id);
                continue;
            }

            if (device.BatteryPercent > threshold)
            {
                continue;
            }

            bool shouldAlert;
            if (!_lastAlertUtcByDevice.TryGetValue(device.Id, out DateTimeOffset lastAlert))
            {
                shouldAlert = true;
            }
            else if (config.RepeatAlertEnabled && (now - lastAlert) >= repeatCooldown)
            {
                shouldAlert = true;
            }
            else
            {
                shouldAlert = false;
            }

            if (shouldAlert)
            {
                _lastAlertUtcByDevice[device.Id] = now;
                triggered.Add(device);
                AlertTriggered?.Invoke(device);

                if (!playedSoundThisCycle)
                {
                    _audioPlayer.PlayAlert(config.CustomSoundPath);
                    playedSoundThisCycle = true;
                }
            }
        }

        return triggered;
    }

    public void ResetAll()
    {
        _lastAlertUtcByDevice.Clear();
    }
}
