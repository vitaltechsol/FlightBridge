using FlightBridge.Common.Interfaces;
using FlightBridge.Core.Configuration;
using FlightBridge.Core.Orchestration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog;

namespace FlightBridge.Core;

/// <summary>
/// Main FlightBridge server that hosts WebSocket endpoint and manages aircraft connections.
/// </summary>
public sealed class FlightBridgeServer : IAsyncDisposable
{
    private readonly Serilog.ILogger _logger;
    private readonly FlightBridgeConfiguration _configuration;
    private WebApplication? _app;
    private AircraftOrchestrator? _orchestrator;
    private WebSocket.WebSocketHandler? _wsHandler;
    private readonly DateTimeOffset _creationTime;
    private DateTimeOffset? _startTime;
    private readonly object _stateLock = new();

    /// <summary>
    /// Gets whether the server is currently running.
    /// </summary>
    public bool IsRunning
    {
        get
        {
            lock (_stateLock)
            {
                return _app != null && _startTime.HasValue;
            }
        }
    }

    /// <summary>
    /// Gets the server uptime, or null if not running.
    /// </summary>
    public TimeSpan? Uptime
    {
        get
        {
            lock (_stateLock)
            {
                return _startTime.HasValue ? DateTimeOffset.UtcNow - _startTime.Value : null;
            }
        }
    }

    /// <summary>
    /// Gets the orchestrator managing aircraft connections.
    /// </summary>
    public AircraftOrchestrator? Orchestrator => _orchestrator;

    public FlightBridgeServer(Serilog.ILogger logger, FlightBridgeConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
        _creationTime = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Starts the FlightBridge server with the provided aircraft modules.
    /// </summary>
    public async Task StartAsync(IEnumerable<IAircraftModule> aircraftModules, CancellationToken cancellationToken = default)
    {
        lock (_stateLock)
        {
            if (_app != null)
            {
                throw new InvalidOperationException("Server is already running");
            }
        }

        _logger.Information("═══════════════════════════════════════════════════");
        _logger.Information("Starting FlightBridge Server v{Version}...", GetVersion());
        _logger.Information("═══════════════════════════════════════════════════");
        _logger.Information("Configuration:");
        _logger.Information("  Port: {Port}", _configuration.Server.Port);
        _logger.Information("  Max Connections: {MaxConnections}", _configuration.Server.MaxConnections);
        _logger.Information("  Auto Detect Aircraft: {AutoDetect}", _configuration.Aircraft.AutoDetectAircraft);

        try
        {
            // Create orchestrator
            _logger.Information("Creating aircraft orchestrator...");
            _orchestrator = new AircraftOrchestrator(_logger, aircraftModules);

            // Create WebSocket handler
            _logger.Information("Creating WebSocket handler...");
            _wsHandler = new WebSocket.WebSocketHandler(_logger, _orchestrator, _configuration.Server.MaxConnections);

            // Build web application
            _logger.Information("Configuring web server...");
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = AppContext.BaseDirectory,
                WebRootPath = AppContext.BaseDirectory,
                Args = Array.Empty<string>()
            });

            // Suppress default logging to console (we use Serilog)
            builder.Logging.ClearProviders();

            // Configure Kestrel
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.ListenAnyIP(_configuration.Server.Port);
            });

            // Add services
            builder.Services.AddSingleton(_logger);
            builder.Services.AddSingleton(_orchestrator);
            builder.Services.AddSingleton(_wsHandler);

            _app = builder.Build();

            // Configure WebSocket middleware
            var webSocketOptions = new WebSocketOptions
            {
                KeepAliveInterval = TimeSpan.FromSeconds(30)
            };

            _app.UseWebSockets(webSocketOptions);

            // Map WebSocket endpoint
            _app.Map("/flightbridge", async context =>
            {
                if (context.WebSockets.IsWebSocketRequest)
                {
                    var clientId = Guid.NewGuid().ToString();
                    using var webSocket = await context.WebSockets.AcceptWebSocketAsync();

                    await _wsHandler.HandleConnectionAsync(webSocket, clientId);
                }
                else
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsync("WebSocket connection required");
                }
            });

            // Start the web server
            _logger.Information("Starting web server...");
            await _app.StartAsync(cancellationToken);

            lock (_stateLock)
            {
                _startTime = DateTimeOffset.UtcNow;
            }

            _logger.Information("✓ WebSocket server started on port {Port}", _configuration.Server.Port);
            _logger.Information("✓ Endpoint: ws://localhost:{Port}/flightbridge", _configuration.Server.Port);

            // Auto-detect aircraft if enabled
            if (_configuration.Aircraft.AutoDetectAircraft)
            {
                _logger.Information("Auto-detecting aircraft...");
                _ = Task.Run(async () =>
                {
                    try
                    {
                        var aircraft = await _orchestrator.DetectAndConnectAsync(cancellationToken);

                        if (aircraft == Common.Enums.AircraftType.Unknown)
                        {
                            _logger.Information("No aircraft detected. Waiting for simulator...");
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.Error(ex, "Error during aircraft auto-detection");
                    }
                }, cancellationToken);
            }

            _logger.Information("═══════════════════════════════════════════════════");
            _logger.Information("✓ FlightBridge Server is READY");
            _logger.Information("═══════════════════════════════════════════════════");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to start FlightBridge Server");

            // Clean up on failure
            await CleanupAsync();

            throw;
        }
    }

    /// <summary>
    /// Stops the FlightBridge server.
    /// </summary>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        lock (_stateLock)
        {
            if (_app == null)
            {
                return;
            }
        }

        _logger.Information("═══════════════════════════════════════════════════");
        _logger.Information("Stopping FlightBridge Server...");
        _logger.Information("═══════════════════════════════════════════════════");

        try
        {
            // Stop web server first to reject new connections
            _logger.Information("Stopping web server...");
            await _app.StopAsync(cancellationToken);

            // Clean up resources
            await CleanupAsync();

            lock (_stateLock)
            {
                _startTime = null;
            }

            _logger.Information("═══════════════════════════════════════════════════");
            _logger.Information("✓ FlightBridge Server stopped");
            _logger.Information("═══════════════════════════════════════════════════");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error during server shutdown");
            throw;
        }
    }

    /// <summary>
    /// Cleans up server resources.
    /// </summary>
    private async Task CleanupAsync()
    {
        // Dispose WebSocket handler
        if (_wsHandler != null)
        {
            _logger.Information("Disposing WebSocket handler...");
            try
            {
                await _wsHandler.DisposeAsync();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error disposing WebSocket handler");
            }
            _wsHandler = null;
        }

        // Dispose orchestrator
        if (_orchestrator != null)
        {
            _logger.Information("Disposing aircraft orchestrator...");
            try
            {
                await _orchestrator.DisposeAsync();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error disposing orchestrator");
            }
            _orchestrator = null;
        }

        // Dispose app
        if (_app != null)
        {
            _logger.Information("Disposing web application...");
            try
            {
                await _app.DisposeAsync();
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error disposing web application");
            }
            _app = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();
    }

    private static string GetVersion()
    {
        var assembly = typeof(FlightBridgeServer).Assembly;
        var version = assembly.GetName().Version;
        return version?.ToString() ?? "1.0.0";
    }
}
