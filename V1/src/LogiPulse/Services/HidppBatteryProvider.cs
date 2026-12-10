using System.Text;
using HidSharp;
using LogiPulse.Models;

namespace LogiPulse.Services;

/// <summary>
/// Direct USB HID++ 2.0 fallback provider using HidSharp.
/// Works independently of Logitech G HUB and discovers device model names & battery levels directly from USB receivers.
/// </summary>
public sealed class HidppBatteryProvider : IBatteryProvider
{
    public string Name => "USB HID++ 2.0";

    public Task<ProviderPollResult> PollAsync(CancellationToken cancellationToken)
    {
        return Task.Run(() => PollSync(cancellationToken), cancellationToken);
    }

    private ProviderPollResult PollSync(CancellationToken cancellationToken)
    {
        var diagnostics = new List<string>();
        var discovered = new Dictionary<string, DeviceBatteryState>(StringComparer.OrdinalIgnoreCase);

        IEnumerable<HidDevice> logitechDevices;
        try
        {
            logitechDevices = DeviceList.Local
                .GetHidDevices(HidppProtocol.LogitechVendorId)
                .ToList();
        }
        catch (Exception ex)
        {
            diagnostics.Add($"[HID++] USB-Enumeration fehlgeschlagen: {ex.Message}");
            return new ProviderPollResult(Array.Empty<DeviceBatteryState>(), false, "HID++ Fehler", diagnostics);
        }

        var candidateEndpoints = new List<(HidDevice Device, bool SupportsLong, bool SupportsShort)>();
        foreach (HidDevice dev in logitechDevices)
        {
            try
            {
                int maxOut = dev.GetMaxOutputReportLength();
                int maxIn = dev.GetMaxInputReportLength();
                bool supportsLong = maxOut >= HidppProtocol.LongReportLength && maxIn >= HidppProtocol.LongReportLength;
                bool supportsShort = maxOut >= HidppProtocol.ShortReportLength && maxIn >= HidppProtocol.ShortReportLength;

                // Vendor HID++ interfaces on Windows expose 20-byte (long) or 7-byte (short) reports.
                if (supportsLong || supportsShort)
                {
                    candidateEndpoints.Add((dev, supportsLong, supportsShort));
                }
            }
            catch
            {
                // Skip inaccessible HID collections.
            }
        }

        diagnostics.Add($"[HID++] {candidateEndpoints.Count} Logitech HID-Schnittstelle(n) gefunden.");

        // Probe direct device index (0xFF for Lightspeed / USB headsets) and receiver slots (1..6).
        byte[] indicesToProbe = { 0xFF, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06 };

        foreach (var (hidDevice, supportsLong, _) in candidateEndpoints)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            HidStream? stream = null;
            try
            {
                if (!hidDevice.TryOpen(out stream))
                {
                    continue;
                }

                stream.ReadTimeout = 180;
                stream.WriteTimeout = 180;
                bool useLong = supportsLong;

                foreach (byte devIdx in indicesToProbe)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        break;
                    }

                    HidppBatteryInfo? battery = QueryBatteryForIndex(stream, devIdx, useLong);
                    if (battery is null)
                    {
                        continue;
                    }

                    string productFallback = SafeGetProductName(hidDevice);
                    (string name, DeviceKind kind) = QueryDeviceIdentity(stream, devIdx, useLong, productFallback);

                    string stableId = $"hidpp:{hidDevice.ProductID:X4}:{devIdx:X2}";
                    if (!discovered.ContainsKey(stableId))
                    {
                        var state = new DeviceBatteryState
                        {
                            Id = stableId,
                            Name = name,
                            Model = name,
                            Kind = kind,
                            BatteryPercent = battery.Percentage,
                            IsCharging = battery.IsCharging,
                            IsOnline = true,
                            Source = Name,
                            LastUpdated = DateTimeOffset.UtcNow
                        };
                        discovered[stableId] = state;
                        diagnostics.Add($"[HID++] {name} ({kind}, PID 0x{hidDevice.ProductID:X4}, Slot 0x{devIdx:X2}): {battery.Percentage}% | Lädt={battery.IsCharging}");
                    }
                }
            }
            catch
            {
                // Skip busy or non-HID++ collections gracefully.
            }
            finally
            {
                stream?.Dispose();
            }
        }

        var list = discovered.Values.ToList();
        return new ProviderPollResult(
            list,
            candidateEndpoints.Count > 0,
            list.Count > 0 ? $"HID++ aktiv ({list.Count} Gerät(e))" : "HID++ bereit (keine Antwort)",
            diagnostics);
    }

    private static HidppBatteryInfo? QueryBatteryForIndex(HidStream stream, byte devIdx, bool useLong)
    {
        // 1. Unified Battery (0x1004) - modern Logitech G Lightspeed devices
        byte? unifiedIdx = QueryFeatureIndex(stream, devIdx, HidppProtocol.FeatureUnifiedBattery, useLong);
        if (unifiedIdx.HasValue)
        {
            byte[]? resp = SendAndWait(stream, HidppProtocol.BuildFunctionRequest(devIdx, unifiedIdx.Value, 0x01, 0, useLong), devIdx, unifiedIdx.Value);
            if (resp is not null)
            {
                HidppBatteryInfo? parsed = HidppProtocol.ParseUnifiedBatteryResponse(resp);
                if (parsed is not null) return parsed;
            }
        }

        // 2. Classic Battery Status (0x1000)
        byte? statusIdx = QueryFeatureIndex(stream, devIdx, HidppProtocol.FeatureBatteryStatus, useLong);
        if (statusIdx.HasValue)
        {
            byte[]? resp = SendAndWait(stream, HidppProtocol.BuildFunctionRequest(devIdx, statusIdx.Value, 0x00, 0, useLong), devIdx, statusIdx.Value);
            if (resp is not null)
            {
                HidppBatteryInfo? parsed = HidppProtocol.ParseBatteryStatusResponse(resp);
                if (parsed is not null) return parsed;
            }
        }

        // 3. Battery Voltage (0x1001) - used by several wireless mice & headsets
        byte? voltageIdx = QueryFeatureIndex(stream, devIdx, HidppProtocol.FeatureBatteryVoltage, useLong);
        if (voltageIdx.HasValue)
        {
            byte[]? resp = SendAndWait(stream, HidppProtocol.BuildFunctionRequest(devIdx, voltageIdx.Value, 0x00, 0, useLong), devIdx, voltageIdx.Value);
            if (resp is not null)
            {
                HidppBatteryInfo? parsed = HidppProtocol.ParseBatteryVoltageResponse(resp);
                if (parsed is not null) return parsed;
            }
        }

        return null;
    }

    private static (string Name, DeviceKind Kind) QueryDeviceIdentity(HidStream stream, byte devIdx, bool useLong, string fallbackName)
    {
        string resolvedName = fallbackName;
        DeviceKind resolvedKind = GHubProtocolParser.InferDeviceKind(string.Empty, fallbackName, string.Empty);

        byte? nameFeatureIdx = QueryFeatureIndex(stream, devIdx, HidppProtocol.FeatureDeviceNameAndType, useLong);
        if (!nameFeatureIdx.HasValue)
        {
            return (resolvedName, resolvedKind);
        }

        // Function 0: getCount -> name length in byte 4
        byte[]? countResp = SendAndWait(stream, HidppProtocol.BuildFunctionRequest(devIdx, nameFeatureIdx.Value, 0x00, 0, useLong), devIdx, nameFeatureIdx.Value);
        if (countResp is not null && !HidppProtocol.IsErrorResponse(countResp) && countResp.Length >= 5)
        {
            int totalLength = Math.Min((int)countResp[4], 48);
            var sb = new StringBuilder();
            int offset = 0;
            while (offset < totalLength)
            {
                byte[]? chunkResp = SendAndWait(
                    stream,
                    HidppProtocol.BuildFunctionRequest(devIdx, nameFeatureIdx.Value, 0x01, (byte)offset, useLong),
                    devIdx,
                    nameFeatureIdx.Value);

                if (chunkResp is null || HidppProtocol.IsErrorResponse(chunkResp) || chunkResp.Length < 5)
                {
                    break;
                }

                int available = Math.Min(chunkResp.Length - 4, totalLength - offset);
                if (available <= 0) break;

                sb.Append(Encoding.UTF8.GetString(chunkResp, 4, available));
                offset += available;
            }

            string fetched = sb.ToString().Trim('\0', ' ');
            if (!string.IsNullOrWhiteSpace(fetched))
            {
                resolvedName = fetched;
            }
        }

        // Function 2: getType -> device type in byte 4
        byte[]? typeResp = SendAndWait(stream, HidppProtocol.BuildFunctionRequest(devIdx, nameFeatureIdx.Value, 0x02, 0, useLong), devIdx, nameFeatureIdx.Value);
        if (typeResp is not null && !HidppProtocol.IsErrorResponse(typeResp) && typeResp.Length >= 5)
        {
            resolvedKind = HidppProtocol.MapHidppDeviceType(typeResp[4], resolvedName);
        }
        else
        {
            resolvedKind = GHubProtocolParser.InferDeviceKind(string.Empty, resolvedName, string.Empty);
        }

        return (resolvedName, resolvedKind);
    }

    private static byte? QueryFeatureIndex(HidStream stream, byte devIdx, ushort featureId, bool useLong)
    {
        byte[] req = HidppProtocol.BuildFeatureIndexRequest(devIdx, featureId, useLong);
        byte[]? resp = SendAndWait(stream, req, devIdx, 0x00);
        return resp is null ? null : HidppProtocol.ParseFeatureIndexResponse(resp);
    }

    private static byte[]? SendAndWait(HidStream stream, byte[] request, byte expectedDevIdx, byte expectedFeatureIdx)
    {
        try
        {
            stream.Write(request);
            byte[] buffer = new byte[Math.Max(request.Length, HidppProtocol.LongReportLength)];
            for (int tries = 0; tries < 5; tries++)
            {
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read < 5) continue;

                byte repId = buffer[0];
                if (repId != HidppProtocol.ShortReportId && repId != HidppProtocol.LongReportId)
                {
                    continue;
                }

                if (buffer[1] != expectedDevIdx)
                {
                    continue;
                }

                if (buffer[2] == 0x8F || buffer[2] == 0xFF)
                {
                    return buffer[..read];
                }

                if (buffer[2] == expectedFeatureIdx && (buffer[3] & 0x0F) == HidppProtocol.SoftwareId)
                {
                    return buffer[..read];
                }
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static string SafeGetProductName(HidDevice dev)
    {
        try
        {
            string name = dev.GetProductName();
            if (!string.IsNullOrWhiteSpace(name))
            {
                return name.Trim();
            }
        }
        catch
        {
            // Ignore descriptor read error.
        }

        return $"Logitech 0x{dev.ProductID:X4}";
    }
}
