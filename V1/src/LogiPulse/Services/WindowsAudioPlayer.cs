using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace LogiPulse.Services;

public sealed class WindowsAudioPlayer : IAudioAlertPlayer
{
    private const uint SndAsync = 0x0001;
    private const uint SndFilename = 0x00020000;
    private readonly object _lock = new();
    private string? _cachedDefaultWavPath;

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern bool PlaySoundW(string? pszSound, IntPtr hmod, uint fdwSound);

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    private static extern int mciSendStringW(
        string lpszCommand,
        StringBuilder? lpszReturnString,
        int cchReturn,
        IntPtr hwndCallback);

    public void PlayAlert(string? customSoundPath)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string? pathToPlay = !string.IsNullOrWhiteSpace(customSoundPath) && File.Exists(customSoundPath)
            ? customSoundPath
            : EnsureDefaultAlertWav();

        if (string.IsNullOrWhiteSpace(pathToPlay) || !File.Exists(pathToPlay))
        {
            return;
        }

        Task.Run(() => PlayFileOnWindows(pathToPlay));
    }

    private void PlayFileOnWindows(string filePath)
    {
        lock (_lock)
        {
            try
            {
                string ext = Path.GetExtension(filePath).ToLowerInvariant();
                if (ext == ".wav")
                {
                    if (PlaySoundW(filePath, IntPtr.Zero, SndFilename | SndAsync))
                    {
                        return;
                    }
                }

                // MCI handles MP3, WAV, WMA natively on Windows without extra dependencies.
                const string alias = "LogiPulseAlert";
                mciSendStringW($"close {alias}", null, 0, IntPtr.Zero);
                int openRes = mciSendStringW($"open \"{filePath}\" alias {alias}", null, 0, IntPtr.Zero);
                if (openRes == 0)
                {
                    mciSendStringW($"play {alias}", null, 0, IntPtr.Zero);
                }
            }
            catch
            {
                // Best-effort audio playback; never crash the widget on audio device errors.
            }
        }
    }

    private string? EnsureDefaultAlertWav()
    {
        if (!string.IsNullOrEmpty(_cachedDefaultWavPath) && File.Exists(_cachedDefaultWavPath))
        {
            return _cachedDefaultWavPath;
        }

        try
        {
            Assembly asm = typeof(WindowsAudioPlayer).Assembly;
            string? resourceName = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("low_battery_alert.wav", StringComparison.OrdinalIgnoreCase));

            if (resourceName is null)
            {
                return null;
            }

            string targetDir = Path.Combine(Path.GetTempPath(), "LogiPulse");
            Directory.CreateDirectory(targetDir);
            string targetFile = Path.Combine(targetDir, "low_battery_alert.wav");

            using Stream? stream = asm.GetManifestResourceStream(resourceName);
            if (stream is null)
            {
                return null;
            }

            using var fs = File.Create(targetFile);
            stream.CopyTo(fs);
            _cachedDefaultWavPath = targetFile;
            return targetFile;
        }
        catch
        {
            return null;
        }
    }
}
