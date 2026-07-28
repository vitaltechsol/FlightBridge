using FlightBridge.Common.Enums;
using FlightBridge.Common.Protocol;
using MessagePack;
using System.Net.WebSockets;

namespace FlightBridge.SDK;

/// <summary>
/// Event args for aircraft connection.
/// </summary>
public sealed class AircraftConnectedEventArgs : EventArgs
{
    public AircraftType AircraftType { get; }
    public string AircraftName { get; }
    public DateTimeOffset Timestamp { get; }

    public AircraftConnectedEventArgs(AircraftConnectedPayload payload)
    {
        AircraftType = payload.AircraftType;
        AircraftName = payload.AircraftName;
        Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(payload.TimestampUtc);
    }
}

/// <summary>
/// Event args for aircraft disconnection.
/// </summary>
public sealed class AircraftDisconnectedEventArgs : EventArgs
{
    public AircraftType AircraftType { get; }
    public string Reason { get; }
    public DateTimeOffset Timestamp { get; }

    public AircraftDisconnectedEventArgs(AircraftDisconnectedPayload payload)
    {
        AircraftType = payload.AircraftType;
        Reason = payload.Reason;
        Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(payload.TimestampUtc);
    }
}

/// <summary>
/// Event args for raw aircraft data.
/// </summary>
public sealed class AircraftDataEventArgs : EventArgs
{
    public AircraftType AircraftType { get; }
    public byte[] Data { get; }
    public DateTimeOffset Timestamp { get; }

    public AircraftDataEventArgs(AircraftType aircraftType, byte[] data, long timestampUtc)
    {
        AircraftType = aircraftType;
        Data = data;
        Timestamp = DateTimeOffset.FromUnixTimeMilliseconds(timestampUtc);
    }
}

/// <summary>
/// Event args for errors.
/// </summary>
public sealed class ErrorEventArgs : EventArgs
{
    public string ErrorCode { get; }
    public string Message { get; }
    public string? Details { get; }

    public ErrorEventArgs(ErrorPayload payload)
    {
        ErrorCode = payload.ErrorCode;
        Message = payload.Message;
        Details = payload.Details;
    }
}

/// <summary>
/// Generic FlightBridge client for WebSocket communication.
/// Connects to FlightBridge server in an aircraft-agnostic way.
/// </summary>
public sealed class FlightBridgeClient : IAsyncDisposable
{
    private readonly ClientWebSocket _webSocket;
    private readonly CancellationTokenSource _disposeCts;
    private Task? _receiveTask;

    // ✅ KEY: Current aircraft is set by server notifications
    private AircraftType? _currentAircraft;

    /// <summary>
    /// Gets the currently active aircraft type on the server.
    /// Null if no aircraft is connected or client is not yet connected.
    /// </summary>
    public AircraftType? CurrentAircraft => _currentAircraft;

    /// <summary>
    /// Gets whether an aircraft is currently connected on the server.
    /// </summary>
    public bool IsAircraftConnected => _currentAircraft.HasValue && _currentAircraft != AircraftType.Unknown;

    /// <summary>
    /// Gets whether the WebSocket is connected to the server.
    /// </summary>
    public bool IsConnected => _webSocket.State == WebSocketState.Open;

    // Generic events - work for any aircraft
    public event EventHandler<AircraftConnectedEventArgs>? AircraftConnected;
    public event EventHandler<AircraftDisconnectedEventArgs>? AircraftDisconnected;
    public event EventHandler<AircraftDataEventArgs>? AircraftDataReceived;
    public event EventHandler<ErrorEventArgs>? ErrorReceived;

    public FlightBridgeClient()
    {
        _webSocket = new ClientWebSocket();
        _disposeCts = new CancellationTokenSource();
    }

    /// <summary>
    /// Connects to the FlightBridge server.
    /// ✅ GENERIC: No aircraft type specified - connection is aircraft-agnostic!
    /// </summary>
    public async Task ConnectAsync(string uri, CancellationToken cancellationToken = default)
    {
        if (_webSocket.State == WebSocketState.Open)
        {
            throw new InvalidOperationException("Already connected");
        }

        await _webSocket.ConnectAsync(new Uri(uri), cancellationToken);

        // Start receive loop
        _receiveTask = Task.Run(() => ReceiveLoopAsync(_disposeCts.Token), _disposeCts.Token);
    }

    /// <summary>
    /// Sends an event/command to the currently active aircraft.
    /// </summary>
    public async Task SendEventAsync(uint eventId, uint parameter, CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
        {
            throw new InvalidOperationException("Not connected to server");
        }

        if (!IsAircraftConnected)
        {
            throw new InvalidOperationException("No aircraft is currently connected");
        }

        var payload = new SendEventPayload
        {
            EventId = eventId,
            Parameter = parameter
        };

        var message = new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = _currentAircraft!.Value,
            MessageType = MessageType.SendEvent,
            Sequence = DateTimeOffset.UtcNow.Ticks,
            TimestampUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Payload = MessagePackSerializer.Serialize(payload)
        };

        await SendMessageAsync(message, cancellationToken);
    }

    /// <summary>
    /// Sends an event/command with explicit aircraft type validation.
    /// </summary>
    public async Task SendEventAsync(AircraftType aircraftType, uint eventId, uint parameter, 
        CancellationToken cancellationToken = default)
    {
        if (!IsAircraftConnected || _currentAircraft != aircraftType)
        {
            throw new InvalidOperationException(
                $"Aircraft {aircraftType} is not currently active. Current: {_currentAircraft}");
        }

        await SendEventAsync(eventId, parameter, cancellationToken);
    }

    /// <summary>
    /// Requests current status from the server.
    /// </summary>
    public async Task GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (!IsConnected)
        {
            throw new InvalidOperationException("Not connected to server");
        }

        var message = new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = _currentAircraft ?? AircraftType.Unknown,
            MessageType = MessageType.GetStatus,
            Sequence = DateTimeOffset.UtcNow.Ticks,
            TimestampUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Payload = null
        };

        await SendMessageAsync(message, cancellationToken);
    }

    /// <summary>
    /// Subscribes to aircraft data updates.
    /// If fields are specified, only those fields will be received (when implemented).
    /// If fields is null or empty, subscribes to all available data.
    /// </summary>
    public async Task SubscribeAsync(params string[]? fields)
    {
        if (!IsConnected)
        {
            throw new InvalidOperationException("Not connected to server");
        }

        var payload = new SubscribePayload
        {
            Fields = fields
        };

        var message = new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = _currentAircraft ?? AircraftType.Unknown,
            MessageType = MessageType.Subscribe,
            Sequence = DateTimeOffset.UtcNow.Ticks,
            TimestampUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Payload = MessagePackSerializer.Serialize(payload)
        };

        await SendMessageAsync(message, CancellationToken.None);
    }

    /// <summary>
    /// Unsubscribes from aircraft data updates.
    /// If fields are specified, unsubscribes from only those fields.
    /// If fields is null or empty, unsubscribes from all data.
    /// </summary>
    public async Task UnsubscribeAsync(params string[]? fields)
    {
        if (!IsConnected)
        {
            throw new InvalidOperationException("Not connected to server");
        }

        var payload = new UnsubscribePayload
        {
            Fields = fields
        };

        var message = new FlightBridgeMessage
        {
            ProtocolVersion = 1,
            Aircraft = _currentAircraft ?? AircraftType.Unknown,
            MessageType = MessageType.Unsubscribe,
            Sequence = DateTimeOffset.UtcNow.Ticks,
            TimestampUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            Payload = MessagePackSerializer.Serialize(payload)
        };

        await SendMessageAsync(message, CancellationToken.None);
    }

    /// <summary>
    /// Disconnects from the server.
    /// </summary>
    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        if (_webSocket.State == WebSocketState.Open)
        {
            await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client disconnect", cancellationToken);
        }

        _disposeCts.Cancel();

        if (_receiveTask != null)
        {
            await _receiveTask;
        }
    }

    private async Task SendMessageAsync(FlightBridgeMessage message, CancellationToken cancellationToken)
    {
        var data = MessagePackSerializer.Serialize(message);
        await _webSocket.SendAsync(data, WebSocketMessageType.Binary, true, cancellationToken);
    }

    private async Task ReceiveLoopAsync(CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024]; // 64KB buffer

        try
        {
            while (!cancellationToken.IsCancellationRequested && _webSocket.State == WebSocketState.Open)
            {
                var result = await _webSocket.ReceiveAsync(buffer, cancellationToken);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Server closed", cancellationToken);
                    break;
                }

                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    var messageData = buffer.AsMemory(0, result.Count).ToArray();
                    var message = MessagePackSerializer.Deserialize<FlightBridgeMessage>(messageData);

                    await HandleMessageAsync(message);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
        catch (Exception)
        {
            // Connection error - could raise event here
            throw;
        }
    }

    private Task HandleMessageAsync(FlightBridgeMessage message)
    {
        switch (message.MessageType)
        {
            case MessageType.AircraftConnected:
                if (message.Payload != null)
                {
                    var payload = MessagePackSerializer.Deserialize<AircraftConnectedPayload>(message.Payload);

                    // ✅ UPDATE: Server tells us which aircraft is active
                    _currentAircraft = payload.AircraftType;

                    AircraftConnected?.Invoke(this, new AircraftConnectedEventArgs(payload));
                }
                break;

            case MessageType.AircraftDisconnected:
                if (message.Payload != null)
                {
                    var payload = MessagePackSerializer.Deserialize<AircraftDisconnectedPayload>(message.Payload);

                    // ✅ UPDATE: Clear current aircraft
                    _currentAircraft = null;

                    AircraftDisconnected?.Invoke(this, new AircraftDisconnectedEventArgs(payload));
                }
                break;

            case MessageType.AircraftData:
                if (message.Payload != null)
                {
                    AircraftDataReceived?.Invoke(this, new AircraftDataEventArgs(
                        message.Aircraft,
                        message.Payload,
                        message.TimestampUtc));
                }
                break;

            case MessageType.Error:
                if (message.Payload != null)
                {
                    var payload = MessagePackSerializer.Deserialize<ErrorPayload>(message.Payload);
                    ErrorReceived?.Invoke(this, new ErrorEventArgs(payload));
                }
                break;

            case MessageType.Heartbeat:
                // Just acknowledge - keep connection alive
                break;

            default:
                // Unknown message type - ignore
                break;
        }

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await DisconnectAsync();
        _webSocket.Dispose();
        _disposeCts.Dispose();
    }
}
