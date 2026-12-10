using System.Text.Json;
using LogiPulse.Models;

namespace LogiPulse.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _configPath;

    public ConfigService(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            _configPath = customPath;
        }
        else
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string folder = Path.Combine(appData, "LogiPulse");
            _configPath = Path.Combine(folder, "config.json");
        }
    }

    public string ConfigPath => _configPath;

    public AppConfig Load()
    {
        try
        {
            if (File.Exists(_configPath))
            {
                string json = File.ReadAllText(_configPath);
                AppConfig? parsed = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (parsed is not null)
                {
                    parsed.ClampValues();
                    return parsed;
                }
            }
        }
        catch
        {
            // Fall back to defaults if config file is corrupted.
        }

        var defaults = new AppConfig();
        defaults.ClampValues();
        return defaults;
    }

    public void Save(AppConfig config)
    {
        config.ClampValues();
        string? directory = Path.GetDirectoryName(_configPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string tempPath = _configPath + ".tmp";
        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, _configPath, overwrite: true);
    }
}
