using FlightBridge.SDK;
using FlightBridge.Common.Enums;

namespace FlightBridge.Examples;

/// <summary>
/// Example demonstrating generic FlightBridge client usage.
/// Shows the key principle: clients connect generically without knowing which aircraft is active.
/// </summary>
class Program
{
    static async Task Main(string[] args)
    {
        Console.WriteLine("FlightBridge Generic Client Example");
        Console.WriteLine("====================================\n");

        // ✅ Create client - no aircraft type specified!
        await using var client = new FlightBridgeClient();

        // Subscribe to generic events
        client.AircraftConnected += (sender, e) =>
        {
            Console.WriteLine($"✓ Aircraft Connected: {e.AircraftType} ({e.AircraftName})");
            Console.WriteLine($"  Timestamp: {e.Timestamp}");

            // Subscribe to all data when aircraft connects
            Console.WriteLine("  Subscribing to all aircraft data...");
            Task.Run(async () =>
            {
                try
                {
                    await client.SubscribeAsync(); // Subscribe to all fields
                    Console.WriteLine("  ✓ Subscribed to all aircraft data");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  ✗ Failed to subscribe: {ex.Message}");
                }
            });
        };

        client.AircraftDisconnected += (sender, e) =>
        {
            Console.WriteLine($"✗ Aircraft Disconnected: {e.AircraftType}");
            Console.WriteLine($"  Reason: {e.Reason}");
        };

        client.AircraftDataReceived += (sender, e) =>
        {
            // Generic data handler - works for any aircraft
            Console.WriteLine($"📊 Data from {e.AircraftType}: {e.Data.Length} bytes");
        };

        client.ErrorReceived += (sender, e) =>
        {
            Console.WriteLine($"❌ Error: {e.ErrorCode} - {e.Message}");
            if (e.Details != null)
            {
                Console.WriteLine($"   Details: {e.Details}");
            }
        };

        try
        {
            // ✅ Generic connection - same for any aircraft!
            Console.WriteLine("Connecting to FlightBridge server...");
            await client.ConnectAsync("ws://localhost:9000/flightbridge");

            Console.WriteLine("✓ Connected to server");
            Console.WriteLine($"  Aircraft Connected: {client.IsAircraftConnected}");
            Console.WriteLine($"  Current Aircraft: {client.CurrentAircraft}\n");

            // Wait for aircraft connection
            Console.WriteLine("Waiting for aircraft to connect...");
            Console.WriteLine("(Load PMDG 737 or 777 in the simulator)\n");

            // Request status
            await Task.Delay(2000);
            await client.GetStatusAsync();

            // Example: Send autopilot altitude command if aircraft is connected
            await Task.Delay(5000);

            if (client.IsAircraftConnected)
            {
                Console.WriteLine($"\nSending test command to {client.CurrentAircraft}...");

                try
                {
                    // Example event ID and parameter (these would be real PMDG SDK values in production)
                    await client.SendEventAsync(0x12345678, 35000);
                    Console.WriteLine("✓ Command sent successfully");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to send command: {ex.Message}");
                }
            }

            // Keep running
            Console.WriteLine("\nPress Ctrl+C to exit...");
            await Task.Delay(Timeout.Infinite);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"\n❌ Error: {ex.Message}");
        }
    }
}
