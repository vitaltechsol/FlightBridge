using Microsoft.Extensions.Configuration;
using System.Text.Json;

namespace FlightBridge.Core.Configuration;

/// <summary>
/// Manages loading and saving FlightBridge configuration.
/// </summary>
public sealed class ConfigurationManager
{
    private const string ConfigFileName = "settings.json";
    private static readonly string DefaultConfigPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "FlightBridge",
        ConfigFileName);

    /// <summary>
    /// Loads configuration from the default location or creates default if not found.
    /// </summary>
    public static FlightBridgeConfiguration Load(string? configPath = null)
    {
        var path = configPath ?? DefaultConfigPath;

        if (!File.Exists(path))
        {
            var defaultConfig = new FlightBridgeConfiguration();
            Save(defaultConfig, path);
            return defaultConfig;
        }

        try
        {
            var configuration = new ConfigurationBuilder()
                .AddJsonFile(path, optional: false, reloadOnChange: false)
                .Build();

            var config = new FlightBridgeConfiguration();
            configuration.Bind(config);
            return config;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"Failed to load configuration from '{path}'. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Saves configuration to the specified path.
    /// </summary>
    public static void Save(FlightBridgeConfiguration configuration, string? configPath = null)
    {
        var path = configPath ?? DefaultConfigPath;
        var directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(configuration, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        File.WriteAllText(path, json);
    }

    /// <summary>
    /// Gets the default configuration directory path.
    /// </summary>
    public static string GetDefaultConfigDirectory()
    {
        return Path.GetDirectoryName(DefaultConfigPath) ?? string.Empty;
    }

    /// <summary>
    /// Gets the default log directory path.
    /// </summary>
    public static string GetDefaultLogDirectory()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "FlightBridge",
            "logs");
    }
}
