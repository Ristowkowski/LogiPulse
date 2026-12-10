using System.Text.Json;
using LogiPulse.Models;

namespace LogiPulse.Services;

public sealed record GHubDeviceDescriptor(
    string Id,
    string Name,
    string Model,
    DeviceKind Kind,
    bool IsOnline,
    bool HasBatteryCapability,
    int? InlineBatteryPercent,
    bool? InlineIsCharging);

public sealed record GHubBatteryReading(
    int Percentage,
    bool IsCharging,
    bool IsOnline);

public static class GHubProtocolParser
{
    public static IReadOnlyList<GHubDeviceDescriptor> ParseDevicesList(string json)
    {
        var results = new List<GHubDeviceDescriptor>();
        if (string.IsNullOrWhiteSpace(json))
        {
            return results;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            if (!TryGetDeviceArray(root, out JsonElement array))
            {
                return results;
            }

            foreach (JsonElement item in array.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                string id = GetString(item, "id", "deviceId", "unitId");
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                string displayName = GetString(item, "extendedDisplayName", "displayName", "name", "deviceModel");
                string model = GetString(item, "deviceModel", "model", "pid", "displayName");
                if (string.IsNullOrWhiteSpace(displayName))
                {
                    displayName = string.IsNullOrWhiteSpace(model) ? $"Logitech {id}" : model;
                }

                string rawType = GetString(item, "deviceType", "type", "category");
                DeviceKind kind = InferDeviceKind(rawType, displayName, model);

                string stateStr = GetString(item, "state", "connectionState", "status");
                bool isOnline = ParseOnlineState(stateStr, item);

                bool hasBattery = DetectBatteryCapability(item, stateStr);
                int? inlinePct = TryGetInlineBatteryPercentage(item);
                bool? inlineCharging = TryGetInlineCharging(item);

                if (inlinePct.HasValue)
                {
                    hasBattery = true;
                }

                results.Add(new GHubDeviceDescriptor(
                    Id: id,
                    Name: displayName.Trim(),
                    Model: model.Trim(),
                    Kind: kind,
                    IsOnline: isOnline,
                    HasBatteryCapability: hasBattery,
                    InlineBatteryPercent: inlinePct,
                    InlineIsCharging: inlineCharging));
            }
        }
        catch
        {
            // Malformed payload is ignored safely and logged by the provider.
        }

        return results;
    }

    public static GHubBatteryReading? ParseBatteryState(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            JsonElement payload = root.TryGetProperty("payload", out JsonElement p) && p.ValueKind == JsonValueKind.Object
                ? p
                : root;

            if (payload.TryGetProperty("battery", out JsonElement nestedBattery) && nestedBattery.ValueKind == JsonValueKind.Object)
            {
                payload = nestedBattery;
            }

            int? pct = TryGetInt(payload, "percentage", "batteryPercentage", "level", "batteryLevel", "charge");
            if (!pct.HasValue)
            {
                return null;
            }

            bool isCharging = TryGetBool(payload, "charging", "isCharging", "pluggedIn") ?? false;
            if (!isCharging)
            {
                string chargingState = GetString(payload, "chargingState", "chargeState", "status");
                if (chargingState.Contains("CHARGING", StringComparison.OrdinalIgnoreCase) &&
                    !chargingState.Contains("DISCHARGING", StringComparison.OrdinalIgnoreCase) &&
                    !chargingState.Contains("NOT", StringComparison.OrdinalIgnoreCase))
                {
                    isCharging = true;
                }
            }

            bool isOnline = true;
            if (TryGetBool(payload, "isOnline", "online", "connected") is bool explicitOnline)
            {
                isOnline = explicitOnline;
            }

            return new GHubBatteryReading(
                Percentage: Math.Clamp(pct.Value, 0, 100),
                IsCharging: isCharging,
                IsOnline: isOnline);
        }
        catch
        {
            return null;
        }
    }

    public static DeviceKind InferDeviceKind(string rawType, string displayName, string model)
    {
        string combined = $"{rawType} {displayName} {model}".ToUpperInvariant();

        if (combined.Contains("HEADSET") || combined.Contains("HEADPHONE") || combined.Contains("AUDIO") ||
            combined.Contains("EARBUD") || combined.Contains("G733") || combined.Contains("G535") ||
            combined.Contains("G435") || combined.Contains("G935") || combined.Contains("ASTRO") ||
            combined.Contains("A50") || combined.Contains("A30") || combined.Contains("PRO X 2") ||
            combined.Contains("PRO X WIRELESS"))
        {
            return DeviceKind.Headset;
        }

        if (combined.Contains("KEYBOARD") || combined.Contains("KEYPAD") || combined.Contains("G915") ||
            combined.Contains("G715") || combined.Contains("G515") || combined.Contains("G613") ||
            combined.Contains("PRO X 60") || combined.Contains("PRO X TKL") || combined.Contains("MX KEYS"))
        {
            return DeviceKind.Keyboard;
        }

        if (combined.Contains("MOUSE") || combined.Contains("SUPERLIGHT") || combined.Contains("G502") ||
            combined.Contains("G305") || combined.Contains("G309") || combined.Contains("G703") ||
            combined.Contains("G903") || combined.Contains("G604") || combined.Contains("MX MASTER") ||
            combined.Contains("PRO WIRELESS"))
        {
            return DeviceKind.Mouse;
        }

        if (combined.Contains("GAMEPAD") || combined.Contains("CONTROLLER") || combined.Contains("WHEEL") ||
            combined.Contains("JOYSTICK") || combined.Contains("F710"))
        {
            return DeviceKind.Gamepad;
        }

        return DeviceKind.Other;
    }

    private static bool TryGetDeviceArray(JsonElement root, out JsonElement array)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            array = root;
            return true;
        }

        if (root.TryGetProperty("payload", out JsonElement payload))
        {
            if (payload.ValueKind == JsonValueKind.Array)
            {
                array = payload;
                return true;
            }

            if (payload.ValueKind == JsonValueKind.Object)
            {
                foreach (string key in new[] { "deviceInfos", "devices", "items" })
                {
                    if (payload.TryGetProperty(key, out JsonElement candidate) && candidate.ValueKind == JsonValueKind.Array)
                    {
                        array = candidate;
                        return true;
                    }
                }
            }
        }

        foreach (string key in new[] { "deviceInfos", "devices" })
        {
            if (root.TryGetProperty(key, out JsonElement candidate) && candidate.ValueKind == JsonValueKind.Array)
            {
                array = candidate;
                return true;
            }
        }

        array = default;
        return false;
    }

    private static bool ParseOnlineState(string stateStr, JsonElement item)
    {
        if (TryGetBool(item, "isOnline", "online", "connected") is bool explicitBool)
        {
            return explicitBool;
        }

        if (string.IsNullOrWhiteSpace(stateStr))
        {
            return true;
        }

        string upper = stateStr.ToUpperInvariant();
        if (upper.Contains("NOT_CONNECTED") || upper.Contains("DISCONNECTED") ||
            upper.Contains("INACTIVE") || upper.Contains("OFFLINE") || upper.Contains("ABSENT"))
        {
            return false;
        }

        return true;
    }

    private static bool DetectBatteryCapability(JsonElement item, string stateStr)
    {
        if (item.TryGetProperty("capabilities", out JsonElement caps) && caps.ValueKind == JsonValueKind.Object)
        {
            if (TryGetBool(caps, "hasBatteryStatus", "hasBattery", "battery") is bool capBool)
            {
                return capBool;
            }
        }

        if (TryGetBool(item, "hasBattery", "isWireless", "wireless") is bool topBool)
        {
            return topBool;
        }

        string connType = GetString(item, "connectionType", "busType", "transport");
        if (connType.Contains("WIRELESS", StringComparison.OrdinalIgnoreCase) ||
            connType.Contains("LIGHTSPEED", StringComparison.OrdinalIgnoreCase) ||
            connType.Contains("BLUETOOTH", StringComparison.OrdinalIgnoreCase) ||
            connType.Contains("RECEIVER", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // If device capabilities aren't explicitly declared, allow probing /battery/{id}/state unless explicitly marked wired.
        if (connType.Equals("USB", StringComparison.OrdinalIgnoreCase) ||
            connType.Equals("WIRED", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !stateStr.Equals("VIRTUAL", StringComparison.OrdinalIgnoreCase);
    }

    private static int? TryGetInlineBatteryPercentage(JsonElement item)
    {
        if (item.TryGetProperty("battery", out JsonElement bat) && bat.ValueKind == JsonValueKind.Object)
        {
            return TryGetInt(bat, "percentage", "batteryPercentage", "level");
        }

        return TryGetInt(item, "batteryPercentage", "batteryLevel");
    }

    private static bool? TryGetInlineCharging(JsonElement item)
    {
        if (item.TryGetProperty("battery", out JsonElement bat) && bat.ValueKind == JsonValueKind.Object)
        {
            return TryGetBool(bat, "charging", "isCharging");
        }

        return TryGetBool(item, "charging", "isCharging");
    }

    private static string GetString(JsonElement obj, params string[] keys)
    {
        foreach (string key in keys)
        {
            if (obj.TryGetProperty(key, out JsonElement el) && el.ValueKind == JsonValueKind.String)
            {
                string? val = el.GetString();
                if (!string.IsNullOrWhiteSpace(val))
                {
                    return val;
                }
            }
        }

        return string.Empty;
    }

    private static int? TryGetInt(JsonElement obj, params string[] keys)
    {
        foreach (string key in keys)
        {
            if (!obj.TryGetProperty(key, out JsonElement el))
            {
                continue;
            }

            if (el.ValueKind == JsonValueKind.Number)
            {
                if (el.TryGetInt32(out int intVal))
                {
                    return intVal;
                }

                if (el.TryGetDouble(out double dblVal))
                {
                    return (int)Math.Round(dblVal);
                }
            }
        }

        return null;
    }

    private static bool? TryGetBool(JsonElement obj, params string[] keys)
    {
        foreach (string key in keys)
        {
            if (!obj.TryGetProperty(key, out JsonElement el))
            {
                continue;
            }

            if (el.ValueKind == JsonValueKind.True)
            {
                return true;
            }

            if (el.ValueKind == JsonValueKind.False)
            {
                return false;
            }
        }

        return null;
    }
}
