using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using LogiPulse.Models;

namespace LogiPulse.Services;

/// <summary>
/// Dynamically queries all connected wireless devices and their real model names & battery percentages
/// from Logitech G HUB's local WebSocket service (ws://localhost:9010).
/// </summary>
public sealed class GHubBatteryProvider : IBatteryProvider
{
    private static readonly Uri GHubEndpoint = new("ws://localhost:9010");
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(3);
    private int _msgCounter;

    public string Name => "Logitech G HUB";

    public async Task<ProviderPollResult> PollAsync(CancellationToken cancellationToken)
    {
        var diagnostics = new List<string>();
        var devices = new List<DeviceBatteryState>();

        using var ws = new ClientWebSocket();
        ws.Options.AddSubProtocol("json");
        ws.Options.SetRequestHeader("Origin", "file://");
        ws.Options.SetRequestHeader("Pragma", "no-cache");
        ws.Options.SetRequestHeader("Cache-Control", "no-cache");

        try
        {
            using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            connectCts.CancelAfter(RequestTimeout);
            await ws.ConnectAsync(GHubEndpoint, connectCts.Token).ConfigureAwait(false);
            diagnostics.Add("[G HUB] Verbunden mit ws://localhost:9010");
        }
        catch (Exception ex)
        {
            diagnostics.Add($"[G HUB] Nicht erreichbar ({ex.GetType().Name}: {ex.Message})");
            return new ProviderPollResult(devices, false, "G HUB nicht erreichbar", diagnostics);
        }

        try
        {
            string? devicesListJson = await SendAndReceiveAsync(ws, "GET", "/devices/list", cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(devicesListJson))
            {
                diagnostics.Add("[G HUB] Leere Antwort auf /devices/list");
                return new ProviderPollResult(devices, true, "G HUB verbunden (keine Geräteliste)", diagnostics);
            }

            IReadOnlyList<GHubDeviceDescriptor> descriptors = GHubProtocolParser.ParseDevicesList(devicesListJson);
            diagnostics.Add($"[G HUB] {descriptors.Count} Gerät(e) in /devices/list gefunden.");

            foreach (GHubDeviceDescriptor desc in descriptors)
            {
                if (!desc.HasBatteryCapability)
                {
                    diagnostics.Add($"[G HUB] Übersprungen (kein Akku): {desc.Name} [{desc.Id}]");
                    continue;
                }

                int? percent = desc.InlineBatteryPercent;
                bool isCharging = desc.InlineIsCharging ?? false;
                bool isOnline = desc.IsOnline;

                // Query dedicated battery endpoint for accurate real-time percentage & charging state.
                string? batteryJson = await SendAndReceiveAsync(
                    ws,
                    "GET",
                    $"/battery/{desc.Id}/state",
                    cancellationToken).ConfigureAwait(false);

                GHubBatteryReading? reading = batteryJson is not null
                    ? GHubProtocolParser.ParseBatteryState(batteryJson)
                    : null;

                if (reading is not null)
                {
                    percent = reading.Percentage;
                    isCharging = reading.IsCharging;
                    isOnline = desc.IsOnline && reading.IsOnline;
                }

                if (!percent.HasValue)
                {
                    diagnostics.Add($"[G HUB] Keine Batteriedaten für {desc.Name} [{desc.Id}] (Status: {(desc.IsOnline ? "Online" : "Offline")})");
                    if (!desc.IsOnline)
                    {
                        devices.Add(new DeviceBatteryState
                        {
                            Id = $"ghub:{desc.Id}",
                            Name = desc.Name,
                            Model = desc.Model,
                            Kind = desc.Kind,
                            BatteryPercent = 0,
                            IsCharging = false,
                            IsOnline = false,
                            Source = Name,
                            LastUpdated = DateTimeOffset.UtcNow
                        });
                    }
                    continue;
                }

                devices.Add(new DeviceBatteryState
                {
                    Id = $"ghub:{desc.Id}",
                    Name = desc.Name,
                    Model = desc.Model,
                    Kind = desc.Kind,
                    BatteryPercent = percent.Value,
                    IsCharging = isCharging,
                    IsOnline = isOnline,
                    Source = Name,
                    LastUpdated = DateTimeOffset.UtcNow
                });

                diagnostics.Add($"[G HUB] {desc.Name} ({desc.Kind}): {percent.Value}% | Lädt={isCharging} | Online={isOnline}");
            }

            return new ProviderPollResult(
                devices,
                true,
                $"G HUB verbunden ({devices.Count} Akku-Geräte)",
                diagnostics);
        }
        catch (Exception ex)
        {
            diagnostics.Add($"[G HUB] Abfragefehler: {ex.Message}");
            return new ProviderPollResult(devices, false, $"G HUB Fehler: {ex.Message}", diagnostics);
        }
        finally
        {
            if (ws.State == WebSocketState.Open)
            {
                try
                {
                    using var closeCts = new CancellationTokenSource(500);
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Done", closeCts.Token).ConfigureAwait(false);
                }
                catch
                {
                    // Ignore close errors.
                }
            }
        }
    }

    private async Task<string?> SendAndReceiveAsync(
        ClientWebSocket ws,
        string verb,
        string path,
        CancellationToken cancellationToken)
    {
        string msgId = Interlocked.Increment(ref _msgCounter).ToString();
        string requestJson = JsonSerializer.Serialize(new
        {
            msgId,
            verb,
            path
        });

        byte[] bytes = Encoding.UTF8.GetBytes(requestJson);
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(RequestTimeout);

        await ws.SendAsync(bytes, WebSocketMessageType.Text, true, timeoutCts.Token).ConfigureAwait(false);

        // Read frames until we get the response matching our msgId or path (G HUB may push unsolicited events).
        var buffer = new byte[16384];
        for (int attempt = 0; attempt < 8; attempt++)
        {
            using var ms = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, timeoutCts.Token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    return null;
                }

                ms.Write(buffer, 0, result.Count);
            }
            while (!result.EndOfMessage);

            string message = Encoding.UTF8.GetString(ms.ToArray());
            if (MatchesRequest(message, msgId, path))
            {
                return message;
            }
        }

        return null;
    }

    private static bool MatchesRequest(string json, string expectedMsgId, string expectedPath)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.TryGetProperty("msgId", out JsonElement idEl) && idEl.GetString() == expectedMsgId)
            {
                return true;
            }

            if (root.TryGetProperty("path", out JsonElement pathEl) &&
                string.Equals(pathEl.GetString(), expectedPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        catch
        {
            return false;
        }

        return false;
    }
}
