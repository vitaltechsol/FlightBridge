namespace FlightBridge.Core.Configuration;

/// <summary>
/// Root configuration model for FlightBridge application settings.
/// </summary>
public sealed class FlightBridgeConfiguration
{
    /// <summary>
    /// WebSocket server settings.
    /// </summary>
    public ServerSettings Server { get; set; } = new();

    /// <summary>
    /// Aircraft module settings.
    /// </summary>
    public AircraftSettings Aircraft { get; set; } = new();

    /// <summary>
    /// Logging configuration.
    /// </summary>
    public LoggingSettings Logging { get; set; } = new();
}

/// <summary>
/// WebSocket server configuration.
/// </summary>
public sealed class ServerSettings
{
    /// <summary>
    /// Port number for the WebSocket server.
    /// </summary>
    public int Port { get; set; } = 9000;

    /// <summary>
    /// Allowed CORS origins for WebSocket connections.
    /// </summary>
    public string[] AllowedOrigins { get; set; } = ["*"];

    /// <summary>
    /// Maximum number of simultaneous client connections.
    /// </summary>
    public int MaxConnections { get; set; } = 10;

    /// <summary>
    /// Require authentication for client connections.
    /// </summary>
    public bool RequireAuthentication { get; set; } = false;

    /// <summary>
    /// Optional API key for authentication (when RequireAuthentication is true).
    /// </summary>
    public string? ApiKey { get; set; }
}

/// <summary>
/// Aircraft module configuration.
/// </summary>
public sealed class AircraftSettings
{
    /// <summary>
    /// Enable PMDG 737 aircraft detection and integration.
    /// </summary>
    public bool EnablePmdg737 { get; set; } = true;

    /// <summary>
    /// Enable PMDG 777 aircraft detection and integration.
    /// </summary>
    public bool EnablePmdg777 { get; set; } = true;

    /// <summary>
    /// Data update rate in milliseconds (how often to poll for aircraft data changes).
    /// </summary>
    public int DataUpdateRateMs { get; set; } = 100;

    /// <summary>
    /// Automatically detect and connect to aircraft when simulator starts.
    /// </summary>
    public bool AutoDetectAircraft { get; set; } = true;

    /// <summary>
    /// Maximum time to wait for aircraft connection in seconds.
    /// </summary>
    public int ConnectionTimeoutSeconds { get; set; } = 30;
}

/// <summary>
/// Logging configuration.
/// </summary>
public sealed class LoggingSettings
{
    /// <summary>
    /// Minimum log level (Verbose, Debug, Information, Warning, Error, Fatal).
    /// </summary>
    public string Level { get; set; } = "Information";

    /// <summary>
    /// Number of days to retain log files.
    /// </summary>
    public int RetainDays { get; set; } = 7;

    /// <summary>
    /// Enable file-based logging.
    /// </summary>
    public bool EnableFileLogging { get; set; } = true;

    /// <summary>
    /// Custom log file path (null for default %APPDATA%\FlightBridge\logs).
    /// </summary>
    public string? LogFilePath { get; set; }
}
