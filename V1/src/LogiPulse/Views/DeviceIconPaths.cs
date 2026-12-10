using Avalonia.Media;
using LogiPulse.Models;

namespace LogiPulse.Views;

public static class DeviceIconPaths
{
    // 24x24 stylized gaming mouse with scroll wheel
    public const string MousePath =
        "M12,2 C8.13,2 5,5.13 5,9 L5,15 C5,18.87 8.13,22 12,22 C15.87,22 19,18.87 19,15 L19,9 C19,5.13 15.87,2 12,2 Z " +
        "M12,4 C14.76,4 17,6.24 17,9 L13,9 L13,4.08 C12.67,4.03 12.34,4 12,4 Z " +
        "M11,4.08 L11,9 L7,9 C7,6.24 9.24,4 12,4 C11.66,4 11.33,4.03 11,4.08 Z " +
        "M17,15 C17,17.76 14.76,20 12,20 C9.24,20 7,17.76 7,15 L7,11 L17,11 L17,15 Z " +
        "M11.2,5.5 L12.8,5.5 L12.8,8.5 L11.2,8.5 Z";

    // 24x24 stylized gaming keyboard with keycap grid & spacebar
    public const string KeyboardPath =
        "M20,5 L4,5 C2.9,5 2,5.9 2,7 L2,17 C2,18.1 2.9,19 4,19 L20,19 C21.1,19 22,18.1 22,17 L22,7 C22,5.9 21.1,5 20,5 Z " +
        "M20,17 L4,17 L4,7 L20,7 L20,17 Z " +
        "M6,9 L8,9 L8,11 L6,11 Z M9.5,9 L11.5,9 L11.5,11 L9.5,11 Z M13,9 L15,9 L15,11 L13,11 Z M16.5,9 L18.5,9 L18.5,11 L16.5,11 Z " +
        "M6,12.5 L8,12.5 L8,14.5 L6,14.5 Z M9.5,12.5 L15,12.5 L15,14.5 L9.5,14.5 Z M16.5,12.5 L18.5,12.5 L18.5,14.5 L16.5,14.5 Z";

    // 24x24 stylized gaming headset with earcups & boom mic
    public const string HeadsetPath =
        "M12,3 C7.03,3 3,7.03 3,12 L3,17 C3,18.66 4.34,20 6,20 L8,20 L8,13 L5,13 L5,12 C5,8.13 8.13,5 12,5 C15.87,5 19,8.13 19,12 L19,13 L16,13 L16,20 L18,20 C19.66,20 21,18.66 21,17 L21,12 C21,7.03 16.97,3 12,3 Z " +
        "M17,20 L17,21 C17,21.55 16.55,22 16,22 L12,22 L12,20.5 L15.5,20.5 L15.5,20 Z";

    // 24x24 wireless gamepad
    public const string GamepadPath =
        "M6,7 L18,7 C20.21,7 22,8.79 22,11 L22,15 C22,17.21 20.21,19 18,19 C16.8,19 15.72,18.47 15,17.63 L13.8,16.2 L10.2,16.2 L9,17.63 C8.28,18.47 7.2,19 6,19 C3.79,19 2,17.21 2,15 L2,11 C2,8.79 3.79,7 6,7 Z " +
        "M7,10 L7,12 L5,12 L5,13.5 L7,13.5 L7,15.5 L8.5,15.5 L8.5,13.5 L10.5,13.5 L10.5,12 L8.5,12 L8.5,10 Z " +
        "M16,11 A1,1 0 1,0 16,13 A1,1 0 1,0 16,11 Z M18.5,12.5 A1,1 0 1,0 18.5,14.5 A1,1 0 1,0 18.5,12.5 Z";

    // 24x24 generic wireless peripheral icon
    public const string OtherPath =
        "M12,3 C7.5,3 3.6,5.2 1.5,8.5 L3.2,9.7 C4.9,7 8.2,5.1 12,5.1 C15.8,5.1 19.1,7 20.8,9.7 L22.5,8.5 C20.4,5.2 16.5,3 12,3 Z " +
        "M12,7.5 C9.1,7.5 6.5,8.9 5,11.1 L6.7,12.3 C7.8,10.7 9.8,9.6 12,9.6 C14.2,9.6 16.2,10.7 17.3,12.3 L19,11.1 C17.5,8.9 14.9,7.5 12,7.5 Z " +
        "M9,14 L15,14 C16.1,14 17,14.9 17,16 L17,19 C17,20.1 16.1,21 15,21 L9,21 C7.9,21 7,20.1 7,19 L7,16 C7,14.9 7.9,14 9,14 Z";

    // Charging lightning bolt
    public const string LightningPath =
        "M13,2 L4,14 L11,14 L10,22 L20,10 L13,10 Z";

    // Critical warning triangle
    public const string WarningPath =
        "M12,2 L2,21 L22,21 Z M11,9 L13,9 L13,14 L11,14 Z M11,16 L13,16 L13,18 L11,18 Z";

    private static readonly Geometry MouseGeometry = Geometry.Parse(MousePath);
    private static readonly Geometry KeyboardGeometry = Geometry.Parse(KeyboardPath);
    private static readonly Geometry HeadsetGeometry = Geometry.Parse(HeadsetPath);
    private static readonly Geometry GamepadGeometry = Geometry.Parse(GamepadPath);
    private static readonly Geometry OtherGeometry = Geometry.Parse(OtherPath);

    public static Geometry GetGeometry(DeviceKind kind) => kind switch
    {
        DeviceKind.Mouse => MouseGeometry,
        DeviceKind.Keyboard => KeyboardGeometry,
        DeviceKind.Headset => HeadsetGeometry,
        DeviceKind.Gamepad => GamepadGeometry,
        _ => OtherGeometry
    };
}
