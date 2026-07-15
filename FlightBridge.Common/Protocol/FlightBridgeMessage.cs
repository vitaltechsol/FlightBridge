using FlightBridge.Common.Enums;
using MessagePack;

namespace FlightBridge.Common.Protocol;

/// <summary>
/// The main message envelope for all FlightBridge WebSocket communication.
/// Uses MessagePack for efficient binary serialization.
/// </summary>
[MessagePackObject]
public sealed class FlightBridgeMessage
{
    /// <summary>
    /// Protocol version for compatibility checking.
    /// </summary>
    [Key(0)]
    public int ProtocolVersion { get; set; } = 1;

    /// <summary>
    /// The aircraft type this message relates to.
    /// </summary>
    [Key(1)]
    public AircraftType Aircraft { get; set; }

    /// <summary>
    /// The type of message being sent.
    /// </summary>
    [Key(2)]
    public MessageType MessageType { get; set; }

    /// <summary>
    /// Sequence number for message ordering and duplicate detection.
    /// </summary>
    [Key(3)]
    public long Sequence { get; set; }

    /// <summary>
    /// UTC timestamp when the message was created (Unix milliseconds).
    /// </summary>
    [Key(4)]
    public long TimestampUtc { get; set; }

    /// <summary>
    /// Message-specific payload data (also MessagePack serialized).
    /// </summary>
    [Key(5)]
    public byte[]? Payload { get; set; }
}
