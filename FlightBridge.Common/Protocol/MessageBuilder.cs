using FlightBridge.Common.Enums;
using MessagePack;

namespace FlightBridge.Common.Protocol;

/// <summary>
/// Helper class for building FlightBridge protocol messages.
/// </summary>
public static class MessageBuilder
{
    private static long _sequenceCounter = 0;

    /// <summary>
    /// Gets the next sequence number for messages.
    /// </summary>
    private static long GetNextSequence()
    {
        return Interlocked.Increment(ref _sequenceCounter);
    }

    /// <summary>
    /// Gets current UTC timestamp in Unix milliseconds.
    /// </summary>
    private static long GetTimestamp()
    {
        return DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }

    /// <summary>
    /// Creates an AircraftConnected message.
    /// </summary>
    public static FlightBridgeMessage CreateAircraftConnected(
        AircraftType aircraftType, 
        string aircraftName,
        string? serverVersion = null)
    {
        var payload = new AircraftConnectedPayload
        {
            AircraftType = aircraftType,
            AircraftName = aircraftName,
            TimestampUtc = GetTimestamp(),
            ServerVersion = serverVersion
        };

        return new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = aircraftType,
            MessageType = MessageType.AircraftConnected,
            Sequence = GetNextSequence(),
            TimestampUtc = GetTimestamp(),
            Payload = MessagePackSerializer.Serialize(payload)
        };
    }

    /// <summary>
    /// Creates an AircraftDisconnected message.
    /// </summary>
    public static FlightBridgeMessage CreateAircraftDisconnected(
        AircraftType aircraftType,
        string reason)
    {
        var payload = new AircraftDisconnectedPayload
        {
            AircraftType = aircraftType,
            Reason = reason,
            TimestampUtc = GetTimestamp()
        };

        return new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = aircraftType,
            MessageType = MessageType.AircraftDisconnected,
            Sequence = GetNextSequence(),
            TimestampUtc = GetTimestamp(),
            Payload = MessagePackSerializer.Serialize(payload)
        };
    }

    /// <summary>
    /// Creates an AircraftData message with raw payload.
    /// </summary>
    public static FlightBridgeMessage CreateAircraftData(
        AircraftType aircraftType,
        byte[] payload)
    {
        return new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = aircraftType,
            MessageType = MessageType.AircraftData,
            Sequence = GetNextSequence(),
            TimestampUtc = GetTimestamp(),
            Payload = payload
        };
    }

    /// <summary>
    /// Creates a Status response message.
    /// </summary>
    public static FlightBridgeMessage CreateStatus(
        AircraftType currentAircraft,
        string? aircraftName,
        bool isConnected,
        int connectedClients,
        long uptimeSeconds)
    {
        var payload = new StatusPayload
        {
            CurrentAircraft = currentAircraft,
            AircraftName = aircraftName,
            IsConnected = isConnected,
            ConnectedClients = connectedClients,
            UptimeSeconds = uptimeSeconds
        };

        return new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = currentAircraft,
            MessageType = MessageType.GetStatus,
            Sequence = GetNextSequence(),
            TimestampUtc = GetTimestamp(),
            Payload = MessagePackSerializer.Serialize(payload)
        };
    }

    /// <summary>
    /// Creates an Error message.
    /// </summary>
    public static FlightBridgeMessage CreateError(
        string errorCode,
        string message,
        string? details = null,
        AircraftType aircraft = AircraftType.Unknown)
    {
        var payload = new ErrorPayload
        {
            ErrorCode = errorCode,
            Message = message,
            Details = details
        };

        return new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = aircraft,
            MessageType = MessageType.Error,
            Sequence = GetNextSequence(),
            TimestampUtc = GetTimestamp(),
            Payload = MessagePackSerializer.Serialize(payload)
        };
    }

    /// <summary>
    /// Creates a Heartbeat message.
    /// </summary>
    public static FlightBridgeMessage CreateHeartbeat(AircraftType currentAircraft = AircraftType.Unknown)
    {
        return new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = currentAircraft,
            MessageType = MessageType.Heartbeat,
            Sequence = GetNextSequence(),
            TimestampUtc = GetTimestamp(),
            Payload = null
        };
    }

    /// <summary>
    /// Serializes a FlightBridgeMessage to MessagePack binary format.
    /// </summary>
    public static byte[] Serialize(FlightBridgeMessage message)
    {
        return MessagePackSerializer.Serialize(message);
    }

    /// <summary>
    /// Deserializes a FlightBridgeMessage from MessagePack binary format.
    /// </summary>
    public static FlightBridgeMessage Deserialize(byte[] data)
    {
        return MessagePackSerializer.Deserialize<FlightBridgeMessage>(data);
    }
}
