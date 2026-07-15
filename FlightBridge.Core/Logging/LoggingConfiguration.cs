using Serilog;
using Serilog.Events;
using FlightBridge.Core.Configuration;

namespace FlightBridge.Core.Logging;

/// <summary>
/// Manages Serilog logger configuration for FlightBridge.
/// </summary>
public static class LoggingConfiguration
{
    /// <summary>
    /// Configures and creates the Serilog logger based on settings.
    /// </summary>
    public static Serilog.ILogger CreateLogger(LoggingSettings settings)
    {
        var logPath = settings.LogFilePath ?? Configuration.ConfigurationManager.GetDefaultLogDirectory();
        var logFile = Path.Combine(logPath, "flightbridge-.log");

        if (!Directory.Exists(logPath))
        {
            Directory.CreateDirectory(logPath);
        }

        var minimumLevel = ParseLogLevel(settings.Level);

        var loggerConfig = new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("System", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .Enrich.WithProperty("Application", "FlightBridge")
            .WriteTo.Debug();

        if (settings.EnableFileLogging)
        {
            loggerConfig.WriteTo.File(
                logFile,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: settings.RetainDays,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}");
        }

        return loggerConfig.CreateLogger();
    }

    /// <summary>
    /// Parses log level string to Serilog LogEventLevel.
    /// </summary>
    private static LogEventLevel ParseLogLevel(string level)
    {
        return level.ToLowerInvariant() switch
        {
            "verbose" => LogEventLevel.Verbose,
            "debug" => LogEventLevel.Debug,
            "information" => LogEventLevel.Information,
            "warning" => LogEventLevel.Warning,
            "error" => LogEventLevel.Error,
            "fatal" => LogEventLevel.Fatal,
            _ => LogEventLevel.Information
        };
    }

    /// <summary>
    /// Creates a logger with default settings.
    /// </summary>
    public static Serilog.ILogger CreateDefaultLogger()
    {
        return CreateLogger(new LoggingSettings());
    }
}
