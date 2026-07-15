namespace FlightBridge.Common.Enums;

/// <summary>
/// Defines the type of message being sent over the WebSocket connection.
/// </summary>
public enum MessageType
{
    // Server → Client messages

    /// <summary>
    /// Notifies clients that an aircraft has been detected and connected.
    /// </summary>
    AircraftConnected = 0,

    /// <summary>
    /// Notifies clients that the aircraft connection has been lost.
    /// </summary>
    AircraftDisconnected = 1,

    /// <summary>
    /// Contains aircraft-specific data (telemetry, status, etc.).
    /// </summary>
    AircraftData = 2,

    /// <summary>
    /// Contains error information from the server.
    /// </summary>
    Error = 3,

    /// <summary>
    /// Heartbeat message to keep the connection alive.
    /// </summary>
    Heartbeat = 4,

    // Client → Server messages

    /// <summary>
    /// Request to send an event/command to the aircraft.
    /// </summary>
    SendEvent = 100,

    /// <summary>
    /// Request to subscribe to specific aircraft data fields.
    /// </summary>
    Subscribe = 101,

    /// <summary>
    /// Request to unsubscribe from aircraft data.
    /// </summary>
    Unsubscribe = 102,

    /// <summary>
    /// Request current server and aircraft connection status.
    /// </summary>
    GetStatus = 103
}
