using FlightBridge.Common.Enums;

namespace FlightBridge.Common.Interfaces;

/// <summary>
/// Event args for aircraft data received from native modules.
/// </summary>
public sealed class AircraftDataReceivedEventArgs : EventArgs
{
    /// <summary>
    /// Raw data from the aircraft module (typically PMDG struct as byte array).
    /// </summary>
    public byte[] Data { get; }

    /// <summary>
    /// Timestamp when the data was received (UTC).
    /// </summary>
    public DateTimeOffset Timestamp { get; }

    public AircraftDataReceivedEventArgs(byte[] data)
    {
        Data = data;
        Timestamp = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Interface that all aircraft modules must implement.
/// </summary>
public interface IAircraftModule : IAsyncDisposable
{
    /// <summary>
    /// Human-readable name of the aircraft (e.g., "PMDG 737-800").
    /// </summary>
    string AircraftName { get; }

    /// <summary>
    /// The aircraft type identifier for protocol messages.
    /// </summary>
    AircraftType AircraftType { get; }

    /// <summary>
    /// Indicates whether the module is currently connected to the aircraft.
    /// </summary>
    bool IsConnected { get; }

    /// <summary>
    /// Attempts to detect and connect to the aircraft via SimConnect.
    /// Returns true if successful, false if aircraft not found or connection failed.
    /// </summary>
    Task<bool> TryConnectAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts the aircraft data streaming after successful connection.
    /// </summary>
    Task StartAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops the aircraft data streaming.
    /// </summary>
    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Raised when new aircraft data is received from SimConnect.
    /// </summary>
    event EventHandler<AircraftDataReceivedEventArgs>? DataReceived;

    /// <summary>
    /// Sends an event/command to the aircraft.
    /// </summary>
    /// <param name="eventId">The aircraft-specific event ID.</param>
    /// <param name="parameter">The parameter value for the event.</param>
    Task SendEventAsync(uint eventId, uint parameter);
}
