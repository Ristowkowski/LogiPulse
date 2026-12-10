using LogiPulse.Models;

namespace LogiPulse.Services;

/// <summary>
/// Interactive demo/test provider allowing the user to simulate battery levels, charging states,
/// critical alerts, and dynamic device additions/removals on any system.
/// </summary>
public sealed class MockBatteryProvider : IBatteryProvider
{
    private readonly object _lock = new();
    private readonly List<DeviceBatteryState> _devices;
    private int _extraCounter;

    public MockBatteryProvider()
    {
        _devices = new List<DeviceBatteryState>
        {
            new()
            {
                Id = "demo:mouse-1",
                Name = "PRO X SUPERLIGHT 2",
                Model = "PRO X SUPERLIGHT 2",
                Kind = DeviceKind.Mouse,
                BatteryPercent = 78,
                IsCharging = false,
                IsOnline = true,
                Source = Name
            },
            new()
            {
                Id = "demo:keyboard-1",
                Name = "G915 X LIGHTSPEED",
                Model = "G915 X LIGHTSPEED",
                Kind = DeviceKind.Keyboard,
                BatteryPercent = 42,
                IsCharging = true,
                IsOnline = true,
                Source = Name
            },
            new()
            {
                Id = "demo:headset-1",
                Name = "G733 LIGHTSPEED",
                Model = "G733 LIGHTSPEED",
                Kind = DeviceKind.Headset,
                BatteryPercent = 8,
                IsCharging = false,
                IsOnline = true,
                Source = Name
            }
        };
    }

    public string Name => "Demo-Modus";

    public Task<ProviderPollResult> PollAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            var snapshot = _devices.Select(d => d with { LastUpdated = DateTimeOffset.UtcNow }).ToList();
            return Task.FromResult(new ProviderPollResult(
                snapshot,
                true,
                $"Demo-Modus aktiv ({snapshot.Count} simulierte Geräte)",
                new[] { $"[Demo] {snapshot.Count} simulierte Logitech-Geräte aktiv." }));
        }
    }

    public IReadOnlyList<DeviceBatteryState> GetCurrentSnapshot()
    {
        lock (_lock)
        {
            return _devices.ToList();
        }
    }

    public void UpdateDevice(string id, int percent, bool isCharging, bool isOnline = true)
    {
        lock (_lock)
        {
            int idx = _devices.FindIndex(d => d.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                _devices[idx] = _devices[idx] with
                {
                    BatteryPercent = Math.Clamp(percent, 0, 100),
                    IsCharging = isCharging,
                    IsOnline = isOnline,
                    LastUpdated = DateTimeOffset.UtcNow
                };
            }
        }
    }

    public void AddExtraDemoDevice()
    {
        lock (_lock)
        {
            _extraCounter++;
            (string name, DeviceKind kind, int pct)[] presets =
            {
                ("F710 WIRELESS GAMEPAD", DeviceKind.Gamepad, 64),
                ("G502 X PLUS", DeviceKind.Mouse, 91),
                ("PRO X 2 LIGHTSPEED", DeviceKind.Headset, 27),
                ("G715 WIRELESS", DeviceKind.Keyboard, 15)
            };

            var preset = presets[(_extraCounter - 1) % presets.Length];
            _devices.Add(new DeviceBatteryState
            {
                Id = $"demo:extra-{_extraCounter}",
                Name = preset.name,
                Model = preset.name,
                Kind = preset.kind,
                BatteryPercent = preset.pct,
                IsCharging = false,
                IsOnline = true,
                Source = Name,
                LastUpdated = DateTimeOffset.UtcNow
            });
        }
    }

    public void RemoveLastExtraDemoDevice()
    {
        lock (_lock)
        {
            int idx = _devices.FindLastIndex(d => d.Id.StartsWith("demo:extra-", StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                _devices.RemoveAt(idx);
            }
        }
    }
}
