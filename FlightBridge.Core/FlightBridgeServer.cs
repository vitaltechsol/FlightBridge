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
    private readonly DateTimeOffset _startTime;

    public bool IsRunning => _app != null;

    public AircraftOrchestrator? Orchestrator => _orchestrator;

    public FlightBridgeServer(Serilog.ILogger logger, FlightBridgeConfiguration configuration)
    {
        _logger = logger;
        _configuration = configuration;
        _startTime = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Starts the FlightBridge server with the provided aircraft modules.
    /// </summary>
    public async Task StartAsync(IEnumerable<IAircraftModule> aircraftModules, CancellationToken cancellationToken = default)
    {
        if (_app != null)
        {
            throw new InvalidOperationException("Server is already running");
        }

        _logger.Information("Starting FlightBridge Server v{Version}...", GetVersion());
        _logger.Information("Configuration:");
        _logger.Information("  Port: {Port}", _configuration.Server.Port);
        _logger.Information("  Max Connections: {MaxConnections}", _configuration.Server.MaxConnections);
        _logger.Information("  Auto Detect Aircraft: {AutoDetect}", _configuration.Aircraft.AutoDetectAircraft);

        // Create orchestrator
        _orchestrator = new AircraftOrchestrator(_logger, aircraftModules);

        // Create WebSocket handler
        _wsHandler = new WebSocket.WebSocketHandler(_logger, _orchestrator);

        // Build web application
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
            WebRootPath = AppContext.BaseDirectory
        });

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
        await _app.StartAsync(cancellationToken);

        _logger.Information("✓ WebSocket server started on port {Port}", _configuration.Server.Port);
        _logger.Information("✓ Endpoint: ws://localhost:{Port}/flightbridge", _configuration.Server.Port);

        // Auto-detect aircraft if enabled
        if (_configuration.Aircraft.AutoDetectAircraft)
        {
            _logger.Information("Auto-detecting aircraft...");
            _ = Task.Run(async () =>
            {
                var aircraft = await _orchestrator.DetectAndConnectAsync(cancellationToken);

                if (aircraft == Common.Enums.AircraftType.Unknown)
                {
                    _logger.Information("No aircraft detected. Waiting for simulator...");
                }
            }, cancellationToken);
        }

        _logger.Information("✓ FlightBridge Server is ready");
    }

    /// <summary>
    /// Stops the FlightBridge server.
    /// </summary>
    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_app == null)
        {
            return;
        }

        _logger.Information("Stopping FlightBridge Server...");

        // Stop web server
        await _app.StopAsync(cancellationToken);

        // Dispose WebSocket handler
        if (_wsHandler != null)
        {
            await _wsHandler.DisposeAsync();
            _wsHandler = null;
        }

        // Dispose orchestrator
        if (_orchestrator != null)
        {
            await _orchestrator.DisposeAsync();
            _orchestrator = null;
        }

        // Dispose app
        await _app.DisposeAsync();
        _app = null;

        _logger.Information("✓ FlightBridge Server stopped");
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
