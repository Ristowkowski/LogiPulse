using LogiPulse.Models;

namespace LogiPulse.Services;

public sealed record AggregatedPollSnapshot(
    IReadOnlyList<DeviceBatteryState> AllDevices,
    IReadOnlyList<DeviceBatteryState> VisibleDevices,
    string PrimaryStatus,
    IReadOnlyList<string> DiagnosticLog);

/// <summary>
/// Merges devices dynamically from Logitech G HUB (primary) and USB HID++ 2.0 (automatic fallback,
/// or optional parallel complement), or serves Demo devices when Demo mode is active.
/// </summary>
public sealed class BatteryAggregatorService
{
    private static readonly HashSet<string> GenericDeviceWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "LOGITECH", "LOGI", "G", "WIRELESS", "LIGHTSPEED", "GAMING",
        "MOUSE", "KEYBOARD", "HEADSET", "HEADPHONES", "GAMEPAD",
        "CONTROLLER", "RECEIVER", "DONGLE", "USB", "EDITION", "HERO"
    };

    private readonly IBatteryProvider _ghubProvider;
    private readonly IBatteryProvider _hidppProvider;
    private readonly MockBatteryProvider _mockProvider;
    private readonly AlertService _alertService;
    private readonly Queue<string> _logRing = new();
    private const int MaxLogEntries = 120;

    public BatteryAggregatorService(
        IBatteryProvider ghubProvider,
        IBatteryProvider hidppProvider,
        MockBatteryProvider mockProvider,
        AlertService alertService)
    {
        _ghubProvider = ghubProvider;
        _hidppProvider = hidppProvider;
        _mockProvider = mockProvider;
        _alertService = alertService;
    }

    public MockBatteryProvider MockProvider => _mockProvider;

    public async Task<AggregatedPollSnapshot> PollAsync(AppConfig config, CancellationToken cancellationToken)
    {
        var merged = new List<DeviceBatteryState>();
        string status;

        if (config.UseDemoMode)
        {
            ProviderPollResult demoRes = await _mockProvider.PollAsync(cancellationToken).ConfigureAwait(false);
            merged.AddRange(demoRes.Devices);
            status = demoRes.StatusMessage;
            AppendDiagnostics(demoRes.DiagnosticLines);
        }
        else
        {
            ProviderPollResult ghubRes = await _ghubProvider.PollAsync(cancellationToken).ConfigureAwait(false);
            AppendDiagnostics(ghubRes.DiagnosticLines);

            if (ghubRes.Devices.Count > 0)
            {
                merged.AddRange(ghubRes.Devices);
            }

            // Use HID++ 2.0 automatically as fallback if G HUB isn't connected or returned 0 devices,
            // or always if the user explicitly enabled combining non-G-HUB USB devices.
            bool shouldPollHidpp = !ghubRes.IsConnected || ghubRes.Devices.Count == 0 || config.AlwaysCombineHidppWithGHub;
            ProviderPollResult? hidRes = null;

            if (shouldPollHidpp)
            {
                hidRes = await _hidppProvider.PollAsync(cancellationToken).ConfigureAwait(false);
                AppendDiagnostics(hidRes.DiagnosticLines);

                foreach (DeviceBatteryState hidDev in hidRes.Devices)
                {
                    bool alreadyPresentFromGHub = merged.Any(existing => AreSamePhysicalDevice(existing, hidDev));
                    if (!alreadyPresentFromGHub)
                    {
                        merged.Add(hidDev);
                    }
                }
            }

            if (ghubRes.IsConnected && merged.Count > 0)
            {
                status = ghubRes.StatusMessage;
            }
            else if (merged.Count > 0 && hidRes is not null)
            {
                status = hidRes.StatusMessage;
            }
            else
            {
                status = ghubRes.IsConnected
                    ? "G HUB verbunden – keine kabellosen Geräte aktiv"
                    : "Warte auf Logitech G HUB oder USB-Dongle...";
            }
        }

        // Order nicely: Mouse -> Keyboard -> Headset -> Gamepad -> Other, then alphabetically by name.
        List<DeviceBatteryState> orderedAll = merged
            .OrderBy(d => (int)d.Kind)
            .ThenBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        HashSet<string> hiddenSet = new(config.HiddenDeviceIds, StringComparer.OrdinalIgnoreCase);
        List<DeviceBatteryState> visible = orderedAll
            .Where(d => !hiddenSet.Contains(d.Id))
            .ToList();

        _alertService.Evaluate(visible, config);

        return new AggregatedPollSnapshot(
            AllDevices: orderedAll,
            VisibleDevices: visible,
            PrimaryStatus: status,
            DiagnosticLog: GetDiagnosticSnapshot());
    }

    /// <summary>
    /// Detects when G HUB and HID++ report the exact same physical Logitech device under slightly
    /// different marketing names (e.g. "PRO 2 Wireless Mouse" vs "PRO 2 LIGHTSPEED").
    /// </summary>
    public static bool AreSamePhysicalDevice(DeviceBatteryState a, DeviceBatteryState b)
    {
        if (a.Id.Equals(b.Id, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        string normA = Normalize(a.DisplayName);
        string normB = Normalize(b.DisplayName);
        if (normA.Equals(normB, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Different known device categories (e.g. Mouse vs Keyboard) are never the same physical device.
        if (a.Kind != DeviceKind.Other && b.Kind != DeviceKind.Other && a.Kind != b.Kind)
        {
            return false;
        }

        if (normA.Length >= 4 && normB.Length >= 4 && (normA.Contains(normB) || normB.Contains(normA)))
        {
            return true;
        }

        // Compare core model tokens after stripping generic marketing suffixes (WIRELESS, LIGHTSPEED, MOUSE, etc.).
        HashSet<string> tokensA = ExtractCoreModelTokens(a.DisplayName);
        HashSet<string> tokensB = ExtractCoreModelTokens(b.DisplayName);

        if (tokensA.Count > 0 && tokensB.Count > 0)
        {
            if (tokensA.SetEquals(tokensB) || tokensA.IsSubsetOf(tokensB) || tokensB.IsSubsetOf(tokensA))
            {
                return true;
            }
        }

        return false;
    }

    public IReadOnlyList<string> GetDiagnosticSnapshot()
    {
        lock (_logRing)
        {
            return _logRing.ToList();
        }
    }

    private void AppendDiagnostics(IEnumerable<string> lines)
    {
        string stamp = DateTime.Now.ToString("HH:mm:ss");
        lock (_logRing)
        {
            foreach (string line in lines)
            {
                _logRing.Enqueue($"[{stamp}] {line}");
                while (_logRing.Count > MaxLogEntries)
                {
                    _logRing.Dequeue();
                }
            }
        }
    }

    private static HashSet<string> ExtractCoreModelTokens(string name)
    {
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var current = new List<char>();

        foreach (char c in name)
        {
            if (char.IsLetterOrDigit(c))
            {
                current.Add(char.ToUpperInvariant(c));
            }
            else if (current.Count > 0)
            {
                AddIfSignificant(tokens, new string(current.ToArray()));
                current.Clear();
            }
        }

        if (current.Count > 0)
        {
            AddIfSignificant(tokens, new string(current.ToArray()));
        }

        return tokens;
    }

    private static void AddIfSignificant(HashSet<string> tokens, string word)
    {
        if (!string.IsNullOrWhiteSpace(word) && !GenericDeviceWords.Contains(word))
        {
            tokens.Add(word);
        }
    }

    private static string Normalize(string s)
    {
        return new string(s.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
    }
}
