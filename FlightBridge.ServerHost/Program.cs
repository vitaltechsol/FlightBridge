using FlightBridge.Core;
using FlightBridge.Core.Configuration;
using FlightBridge.Core.Logging;
using FlightBridge.Core.Modules;
using FlightBridge.Common.Interfaces;
using Serilog;

namespace FlightBridge.ServerHost;

/// <summary>
/// Console host for testing the FlightBridge server.
/// Provides a simple way to start/stop the server without the WinUI app.
/// </summary>
class Program
{
    private static FlightBridgeServer? _server;
    private static Serilog.ILogger? _logger;

    static async Task Main(string[] args)
    {
        Console.WriteLine("═══════════════════════════════════════════════════");
        Console.WriteLine("    FlightBridge Server - Test Host v1.0");
        Console.WriteLine("═══════════════════════════════════════════════════\n");

        // Set up graceful shutdown
        var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (sender, e) =>
        {
            e.Cancel = true;
            Console.WriteLine("\n⚠ Shutdown signal received...");
            cts.Cancel();
        };

        try
        {
            // Load configuration
            Console.WriteLine("📝 Loading configuration...");
            var config = FlightBridge.Core.Configuration.ConfigurationManager.Load();
            Console.WriteLine($"   Port: {config.Server.Port}");
            Console.WriteLine($"   Max Connections: {config.Server.MaxConnections}");
            Console.WriteLine($"   Auto-detect Aircraft: {config.Aircraft.AutoDetectAircraft}\n");

            // Set up logging
            Console.WriteLine("📋 Initializing logging...");
            _logger = LoggingConfiguration.CreateLogger(config.Logging);
            Log.Logger = (Serilog.Core.Logger)_logger;
            _logger.Information("FlightBridge Server Host starting...");
            Console.WriteLine("   ✓ Logging initialized\n");

            // Create server
            Console.WriteLine("🚀 Creating server...");
            _server = new FlightBridgeServer(_logger, config);

            // Create available aircraft modules
            // TODO: Enable when native DLL is available (Phase 3)
            var aircraftModules = Array.Empty<IAircraftModule>();
            /*
            var aircraftModules = new[]
            {
                new Pmdg737Module(_logger)
            };
            */
            Console.WriteLine($"   ✓ Server created (aircraft modules will be added in Phase 3)\n");

            // Start server
            Console.WriteLine("▶ Starting WebSocket server...");
            await _server.StartAsync(aircraftModules, cts.Token);

            Console.WriteLine("\n═══════════════════════════════════════════════════");
            Console.WriteLine("    ✓ FlightBridge Server is RUNNING");
            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine($"\n📡 WebSocket Endpoint: ws://localhost:{config.Server.Port}/flightbridge");
            Console.WriteLine("\n💡 Test with the example client:");
            Console.WriteLine("   dotnet run --project FlightBridge.Examples");
            Console.WriteLine("\n⌨  Press Ctrl+C to shutdown...\n");

            // Display server status
            await DisplayServerStatusAsync(config.Server.Port, cts.Token);

            // Wait for shutdown
            await Task.Delay(Timeout.Infinite, cts.Token);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("\n⚠ Shutdown initiated...");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\n❌ Fatal error: {ex.Message}");
            _logger?.Error(ex, "Fatal error in server host");
            Environment.ExitCode = 1;
        }
        finally
        {
            // Clean shutdown
            if (_server != null)
            {
                Console.WriteLine("⏹ Stopping server...");
                await _server.StopAsync();
                await _server.DisposeAsync();
                Console.WriteLine("   ✓ Server stopped\n");
            }

            _logger?.Information("FlightBridge Server Host shutdown complete");
            Log.CloseAndFlush();

            Console.WriteLine("═══════════════════════════════════════════════════");
            Console.WriteLine("    FlightBridge Server - Shutdown Complete");
            Console.WriteLine("═══════════════════════════════════════════════════\n");
        }
    }

    private static async Task DisplayServerStatusAsync(int port, CancellationToken cancellationToken)
    {
        _ = Task.Run(async () =>
        {
            var lastMinute = DateTime.UtcNow;

            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(5000, cancellationToken);

                // Display status update every minute
                var now = DateTime.UtcNow;
                if ((now - lastMinute).TotalMinutes >= 1)
                {
                    lastMinute = now;

                    if (_server?.Orchestrator != null)
                    {
                        Console.WriteLine($"[{now:HH:mm:ss}] Status: " +
                            $"Aircraft={_server.Orchestrator.CurrentAircraftType?.ToString() ?? "None"}, " +
                            $"Connected={_server.Orchestrator.IsAircraftConnected}");
                    }
                }
            }
        }, cancellationToken);
    }
}
