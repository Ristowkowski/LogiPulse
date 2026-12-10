using LogiPulse.Models;

namespace LogiPulse.Services;

public sealed record ProviderPollResult(
    IReadOnlyList<DeviceBatteryState> Devices,
    bool IsConnected,
    string StatusMessage,
    IReadOnlyList<string> DiagnosticLines);

public interface IBatteryProvider
{
    string Name { get; }
    Task<ProviderPollResult> PollAsync(CancellationToken cancellationToken);
}
