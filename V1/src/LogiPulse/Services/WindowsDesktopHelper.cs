using System.Runtime.InteropServices;
using System.Text;

namespace LogiPulse.Services;

public static class WindowsDesktopHelper
{
    private const int GwlExStyle = -20;
    private const nint WsExToolWindow = 0x00000080;
    private const nint WsExAppWindow = 0x00040000;

    private static readonly IntPtr HwndBottom = new(1);
    private static readonly IntPtr HwndTopMost = new(-1);
    private static readonly IntPtr HwndNoTopMost = new(-2);

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;

    private static readonly UIntPtr HkeyCurrentUser = new(0x80000001u);
    private const uint KeyQueryValue = 0x0001;
    private const uint KeySetValue = 0x0002;
    private const uint RegSz = 1;
    private const int ErrorSuccess = 0;

    private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppValueName = "LogiPulse";

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr64(IntPtr hWnd, int nIndex, nint dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegCreateKeyExW(
        UIntPtr hKey,
        string lpSubKey,
        uint reserved,
        string? lpClass,
        uint dwOptions,
        uint samDesired,
        IntPtr lpSecurityAttributes,
        out IntPtr phkResult,
        out uint lpdwDisposition);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegOpenKeyExW(
        UIntPtr hKey,
        string lpSubKey,
        uint ulOptions,
        uint samDesired,
        out IntPtr phkResult);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegSetValueExW(
        IntPtr hKey,
        string lpValueName,
        uint reserved,
        uint dwType,
        byte[] lpData,
        uint cbData);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegDeleteValueW(IntPtr hKey, string lpValueName);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int RegQueryValueExW(
        IntPtr hKey,
        string lpValueName,
        IntPtr lpReserved,
        out uint lpType,
        byte[]? lpData,
        ref uint lpcbData);

    [DllImport("advapi32.dll")]
    private static extern int RegCloseKey(IntPtr hKey);

    /// <summary>
    /// Hides the widget window from Alt+Tab and the taskbar using WS_EX_TOOLWINDOW.
    /// </summary>
    public static void ApplyToolWindowStyle(IntPtr hwnd)
    {
        if (!OperatingSystem.IsWindows() || hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            nint exStyle = GetWindowLongPtr64(hwnd, GwlExStyle);
            exStyle = (exStyle | WsExToolWindow) & ~WsExAppWindow;
            SetWindowLongPtr64(hwnd, GwlExStyle, exStyle);
            SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpFrameChanged);
        }
        catch
        {
            // Ignore on unsupported window handles.
        }
    }

    /// <summary>
    /// Pins the window either behind normal windows (desktop widget mode) or always on top.
    /// </summary>
    public static void ApplyZOrder(IntPtr hwnd, bool alwaysOnTop)
    {
        if (!OperatingSystem.IsWindows() || hwnd == IntPtr.Zero)
        {
            return;
        }

        try
        {
            if (alwaysOnTop)
            {
                SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            }
            else
            {
                SetWindowPos(hwnd, HwndNoTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
                SetWindowPos(hwnd, HwndBottom, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
            }
        }
        catch
        {
            // Best-effort Win32 Z-order adjustment.
        }
    }

    /// <summary>
    /// Reads whether LogiPulse is currently registered in HKCU\...\Run for Windows startup.
    /// </summary>
    public static bool IsAutostartEnabled()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            int openResult = RegOpenKeyExW(HkeyCurrentUser, RunRegistryKey, 0, KeyQueryValue, out IntPtr hKey);
            if (openResult != ErrorSuccess || hKey == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                uint size = 0;
                int queryResult = RegQueryValueExW(hKey, AppValueName, IntPtr.Zero, out _, null, ref size);
                return queryResult == ErrorSuccess && size > 2;
            }
            finally
            {
                RegCloseKey(hKey);
            }
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Configures or removes the current-user Windows autostart entry directly via Win32 advapi32.dll.
    /// No admin privileges or external subprocesses required.
    /// </summary>
    public static bool SetAutostart(bool enabled)
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        try
        {
            int createRes = RegCreateKeyExW(
                HkeyCurrentUser,
                RunRegistryKey,
                0,
                null,
                0,
                KeySetValue | KeyQueryValue,
                IntPtr.Zero,
                out IntPtr hKey,
                out _);

            if (createRes != ErrorSuccess || hKey == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                if (enabled)
                {
                    string? exePath = Environment.ProcessPath;
                    if (string.IsNullOrWhiteSpace(exePath))
                    {
                        return false;
                    }

                    string value = $"\"{exePath}\"";
                    byte[] bytes = Encoding.Unicode.GetBytes(value + "\0");
                    return RegSetValueExW(hKey, AppValueName, 0, RegSz, bytes, (uint)bytes.Length) == ErrorSuccess;
                }
                else
                {
                    int delRes = RegDeleteValueW(hKey, AppValueName);
                    // Error 2 = ERROR_FILE_NOT_FOUND (already removed) -> treat as success.
                    return delRes == ErrorSuccess || delRes == 2;
                }
            }
            finally
            {
                RegCloseKey(hKey);
            }
        }
        catch
        {
            return false;
        }
    }
}
