using LogiPulse.Models;

namespace LogiPulse.Services;

public sealed record HidppBatteryInfo(int Percentage, bool IsCharging);

/// <summary>
/// Pure HID++ 2.0 packet builder and response parser for Logitech wireless receivers and Lightspeed dongles.
/// </summary>
public static class HidppProtocol
{
    public const int LogitechVendorId = 0x046D;
    public const byte ShortReportId = 0x10;
    public const byte LongReportId = 0x11;
    public const int ShortReportLength = 7;
    public const int LongReportLength = 20;

    public const ushort FeatureRoot = 0x0000;
    public const ushort FeatureDeviceNameAndType = 0x0005;
    public const ushort FeatureBatteryStatus = 0x1000;
    public const ushort FeatureBatteryVoltage = 0x1001;
    public const ushort FeatureUnifiedBattery = 0x1004;

    public const byte SoftwareId = 0x0A; // Distinct software nibble to match our own responses

    public static byte[] BuildFeatureIndexRequest(byte deviceIndex, ushort featureId, bool useLongReport = true)
    {
        byte[] packet = new byte[useLongReport ? LongReportLength : ShortReportLength];
        packet[0] = useLongReport ? LongReportId : ShortReportId;
        packet[1] = deviceIndex;
        packet[2] = 0x00; // Root feature index is always 0x00
        packet[3] = (byte)((0x00 << 4) | SoftwareId); // Function 0: getFeature
        packet[4] = (byte)(featureId >> 8);
        packet[5] = (byte)(featureId & 0xFF);
        return packet;
    }

    public static byte[] BuildFunctionRequest(byte deviceIndex, byte featureIndex, byte functionId, byte arg0 = 0, bool useLongReport = true)
    {
        byte[] packet = new byte[useLongReport ? LongReportLength : ShortReportLength];
        packet[0] = useLongReport ? LongReportId : ShortReportId;
        packet[1] = deviceIndex;
        packet[2] = featureIndex;
        packet[3] = (byte)((functionId << 4) | SoftwareId);
        packet[4] = arg0;
        return packet;
    }

    public static bool IsErrorResponse(ReadOnlySpan<byte> response)
    {
        return response.Length >= 5 && (response[2] == 0x8F || response[2] == 0xFF);
    }

    public static byte? ParseFeatureIndexResponse(ReadOnlySpan<byte> response)
    {
        if (response.Length < 5 || IsErrorResponse(response))
        {
            return null;
        }

        byte featureIndex = response[4];
        return featureIndex == 0 ? null : featureIndex;
    }

    /// <summary>
    /// Parses HID++ 2.0 Unified Battery (0x1004, function 1: get_status).
    /// Byte 4: state_of_charge (0..100%), Byte 5: level flags, Byte 6: charging_status (1..4 = charging).
    /// </summary>
    public static HidppBatteryInfo? ParseUnifiedBatteryResponse(ReadOnlySpan<byte> response)
    {
        if (response.Length < 7 || IsErrorResponse(response))
        {
            return null;
        }

        int pct = response[4];
        byte chargingStatus = response[6];

        if (pct == 0 && response[5] > 0)
        {
            // Fallback to coarse level bitmask when exact percentage is unavailable.
            pct = response[5] switch
            {
                >= 8 => 90,
                >= 4 => 55,
                >= 2 => 20,
                _ => 5
            };
        }

        if (pct > 100)
        {
            return null;
        }

        // 0 = discharging, 1 = recharging, 2 = almost full, 3 = full, 4 = slow recharge
        bool isCharging = chargingStatus is 1 or 2 or 3 or 4;
        return new HidppBatteryInfo(Math.Clamp(pct, 0, 100), isCharging);
    }

    /// <summary>
    /// Parses HID++ 2.0 Battery Status (0x1000, function 0: GetBatteryLevelStatus).
    /// Byte 4: discharge level (0..100%), Byte 6: status (1..4 = charging).
    /// </summary>
    public static HidppBatteryInfo? ParseBatteryStatusResponse(ReadOnlySpan<byte> response)
    {
        if (response.Length < 7 || IsErrorResponse(response))
        {
            return null;
        }

        int pct = response[4];
        if (pct > 100)
        {
            return null;
        }

        byte status = response[6];
        bool isCharging = status is 1 or 2 or 3 or 4;
        return new HidppBatteryInfo(Math.Clamp(pct, 0, 100), isCharging);
    }

    /// <summary>
    /// Parses HID++ 2.0 Battery Voltage (0x1001, function 0: getBatteryVoltage).
    /// Bytes 4-5: big-endian millivolts, Byte 6: flags (bit 7 = external power / charging).
    /// </summary>
    public static HidppBatteryInfo? ParseBatteryVoltageResponse(ReadOnlySpan<byte> response)
    {
        if (response.Length < 7 || IsErrorResponse(response))
        {
            return null;
        }

        int millivolts = (response[4] << 8) | response[5];
        if (millivolts < 3000 || millivolts > 4500)
        {
            return null;
        }

        byte flags = response[6];
        bool isCharging = (flags & 0x80) != 0;
        int pct = MillivoltsToLiPoPercent(millivolts);
        return new HidppBatteryInfo(pct, isCharging);
    }

    public static int MillivoltsToLiPoPercent(int millivolts)
    {
        // Standard single-cell Li-Po curve used across Logitech G Lightspeed peripherals.
        (int mv, int pct)[] curve =
        {
            (4186, 100), (4156, 95), (4120, 90), (4080, 85), (4040, 80),
            (3995, 75),  (3955, 70), (3915, 65), (3875, 60), (3840, 55),
            (3810, 50),  (3785, 45), (3765, 40), (3745, 35), (3725, 30),
            (3705, 25),  (3685, 20), (3655, 15), (3615, 10), (3550, 5), (3400, 0)
        };

        if (millivolts >= curve[0].mv) return 100;
        if (millivolts <= curve[^1].mv) return 0;

        for (int i = 0; i < curve.Length - 1; i++)
        {
            var high = curve[i];
            var low = curve[i + 1];
            if (millivolts <= high.mv && millivolts >= low.mv)
            {
                double ratio = (double)(millivolts - low.mv) / (high.mv - low.mv);
                return (int)Math.Round(low.pct + ratio * (high.pct - low.pct));
            }
        }

        return 0;
    }

    public static DeviceKind MapHidppDeviceType(byte hidppTypeByte, string fallbackName)
    {
        return hidppTypeByte switch
        {
            0 => DeviceKind.Keyboard,
            3 => DeviceKind.Mouse,
            6 => DeviceKind.Gamepad,
            8 => DeviceKind.Headset,
            _ => GHubProtocolParser.InferDeviceKind(string.Empty, fallbackName, string.Empty)
        };
    }
}
