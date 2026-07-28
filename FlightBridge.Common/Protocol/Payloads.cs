using FlightBridge.Common.Enums;
using MessagePack;

namespace FlightBridge.Common.Protocol;

/// <summary>
/// Payload for AircraftConnected message.
/// Sent by server when an aircraft becomes active.
/// </summary>
[MessagePackObject]
public sealed class AircraftConnectedPayload
{
    /// <summary>
    /// The type of aircraft that connected.
    /// </summary>
    [Key(0)]
    public AircraftType AircraftType { get; set; }

    /// <summary>
    /// Human-readable name of the aircraft (e.g., "PMDG 737-800").
    /// </summary>
    [Key(1)]
    public string AircraftName { get; set; } = string.Empty;

    /// <summary>
    /// Timestamp when the aircraft connected (Unix milliseconds).
    /// </summary>
    [Key(2)]
    public long TimestampUtc { get; set; }

    /// <summary>
    /// Optional: Server version for client compatibility checking.
    /// </summary>
    [Key(3)]
    public string? ServerVersion { get; set; }
}

/// <summary>
/// Payload for AircraftDisconnected message.
/// Sent by server when the active aircraft disconnects.
/// </summary>
[MessagePackObject]
public sealed class AircraftDisconnectedPayload
{
    /// <summary>
    /// The type of aircraft that disconnected.
    /// </summary>
    [Key(0)]
    public AircraftType AircraftType { get; set; }

    /// <summary>
    /// Reason for disconnection.
    /// </summary>
    [Key(1)]
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    /// Timestamp when the aircraft disconnected (Unix milliseconds).
    /// </summary>
    [Key(2)]
    public long TimestampUtc { get; set; }
}

/// <summary>
/// Payload for SendEvent message (client to server).
/// </summary>
[MessagePackObject]
public sealed class SendEventPayload
{
    /// <summary>
    /// The aircraft-specific event ID.
    /// </summary>
    [Key(0)]
    public uint EventId { get; set; }

    /// <summary>
    /// The parameter value for the event.
    /// </summary>
    [Key(1)]
    public uint Parameter { get; set; }
}

/// <summary>
/// Payload for GetStatus request/response.
/// </summary>
[MessagePackObject]
public sealed class StatusPayload
{
    /// <summary>
    /// Current aircraft type (Unknown if none connected).
    /// </summary>
    [Key(0)]
    public AircraftType CurrentAircraft { get; set; }

    /// <summary>
    /// Human-readable aircraft name.
    /// </summary>
    [Key(1)]
    public string? AircraftName { get; set; }

    /// <summary>
    /// Whether an aircraft is currently connected.
    /// </summary>
    [Key(2)]
    public bool IsConnected { get; set; }

    /// <summary>
    /// Number of connected WebSocket clients.
    /// </summary>
    [Key(3)]
    public int ConnectedClients { get; set; }

    /// <summary>
    /// Server uptime in seconds.
    /// </summary>
    [Key(4)]
    public long UptimeSeconds { get; set; }
}

/// <summary>
/// Payload for Error messages.
/// </summary>
[MessagePackObject]
public sealed class ErrorPayload
{
    /// <summary>
    /// Error code for programmatic handling.
    /// </summary>
    [Key(0)]
    public string ErrorCode { get; set; } = string.Empty;

    /// <summary>
    /// Human-readable error message.
    /// </summary>
    [Key(1)]
    public string Message { get; set; } = string.Empty;

    /// <summary>
    /// Optional additional details.
    /// </summary>
    [Key(2)]
    public string? Details { get; set; }
}

/// <summary>
/// Payload for Subscribe message (client to server).
/// Allows clients to request specific aircraft data fields.
/// </summary>
[MessagePackObject]
public sealed class SubscribePayload
{
    /// <summary>
    /// List of field names to subscribe to.
    /// Empty or null means subscribe to all available fields.
    /// </summary>
    [Key(0)]
    public string[]? Fields { get; set; }
}

/// <summary>
/// Payload for Unsubscribe message (client to server).
/// </summary>
[MessagePackObject]
public sealed class UnsubscribePayload
{
    /// <summary>
    /// Optional: specific fields to unsubscribe from.
    /// If null or empty, unsubscribes from all data.
    /// </summary>
    [Key(0)]
    public string[]? Fields { get; set; }
}
