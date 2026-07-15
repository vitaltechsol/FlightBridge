using FlightBridge.Common.Enums;
using FlightBridge.Core.Configuration;
using FlightBridge.Core.Logging;
using FlightBridge.Core.Modules;
using Serilog;

namespace FlightBridge.Core.Tests;

/// <summary>
/// Simple test program to verify P/Invoke interop with native PMDG 737 module.
/// This will be replaced with proper unit tests later.
/// </summary>
public static class Program
{
    public static async Task Main(string[] args)
    {
        // Create logger
        var logger = LoggingConfiguration.CreateDefaultLogger();
        Log.Logger = logger;

        logger.Information("FlightBridge P/Invoke Test Starting...");

        try
        {
            // Note: This test requires the native DLL to be built and available
            // For now, it will fail since we haven't built the C++ project yet
            logger.Information("Creating PMDG 737 module...");

            await using var module = new Pmdg737Module(logger);

            logger.Information("Module created successfully!");
            logger.Information("Aircraft: {Name} ({Type})", module.AircraftName, module.AircraftType);

            // Set up data received handler
            var dataReceivedCount = 0;
            module.DataReceived += (sender, args) =>
            {
                dataReceivedCount++;
                logger.Information("Data received #{Count}: {Length} bytes", dataReceivedCount, args.Data.Length);

                // Show first few bytes
                var preview = string.Join(" ", args.Data.Take(8).Select(b => b.ToString("X2")));
                logger.Information("  Data preview: {Preview}...", preview);
            };

            // Try to connect
            logger.Information("Attempting to connect...");
            var connected = await module.TryConnectAsync();

            if (connected)
            {
                logger.Information("Connected successfully!");

                // Start data streaming
                logger.Information("Starting data streaming...");
                await module.StartAsync();

                logger.Information("Receiving data for 5 seconds...");
                await Task.Delay(TimeSpan.FromSeconds(5));

                // Try sending an event
                logger.Information("Sending test event...");
                await module.SendEventAsync(eventId: 0x12345678, parameter: 100);

                // Wait a bit more
                await Task.Delay(TimeSpan.FromSeconds(2));

                // Stop
                logger.Information("Stopping data streaming...");
                await module.StopAsync();

                logger.Information("Test completed successfully! Received {Count} data callbacks.", dataReceivedCount);
            }
            else
            {
                logger.Warning("Failed to connect to aircraft");
            }
        }
        catch (Exception ex)
        {
            logger.Error(ex, "Test failed with exception");
            return;
        }

        logger.Information("FlightBridge P/Invoke Test Completed.");
    }
}
