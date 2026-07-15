using FlightBridge.Common.Enums;
using FlightBridge.Common.Interfaces;
using FlightBridge.Common.Protocol;
using FlightBridge.Core.Orchestration;
using MessagePack;
using Serilog;
using System.Collections.Concurrent;
using System.Net.WebSockets;

namespace FlightBridge.Core.WebSocket;

/// <summary>
/// Manages WebSocket connections and message routing.
/// Bridges aircraft orchestrator with WebSocket clients.
/// </summary>
public sealed class WebSocketHandler : IAsyncDisposable
{
    private readonly Serilog.ILogger _logger;
    private readonly AircraftOrchestrator _orchestrator;
    private readonly int _maxConnections;

    // Track all connected clients
    private readonly ConcurrentDictionary<string, System.Net.WebSockets.WebSocket> _clients = new();

    // Rate limiters per client
    private readonly ConcurrentDictionary<string, RateLimiter> _rateLimiters = new();

    private readonly CancellationTokenSource _disposeCts = new();
    private Task? _heartbeatTask;

    private const int HeartbeatIntervalSeconds = 30;
    private const int MaxCommandsPerSecond = 100; // 100 commands/second per client
    private const int CommandRefillIntervalMs = 10; // Refill 1 token every 10ms = 100/second

    public int ConnectedClientCount => _clients.Count;

    public WebSocketHandler(Serilog.ILogger logger, AircraftOrchestrator orchestrator, int maxConnections = 10)
    {
        _logger = logger;
        _orchestrator = orchestrator;
        _maxConnections = maxConnections;

        // Subscribe to orchestrator events
        _orchestrator.AircraftConnected += OnAircraftConnected;
        _orchestrator.AircraftDisconnected += OnAircraftDisconnected;
        _orchestrator.AircraftDataReceived += OnAircraftDataReceived;

        // Start heartbeat task
        _heartbeatTask = Task.Run(() => HeartbeatLoopAsync(_disposeCts.Token));
        _logger.Information("WebSocket handler initialized with heartbeat interval of {Interval}s and max connections of {MaxConnections}", HeartbeatIntervalSeconds, _maxConnections);
    }

    /// <summary>
    /// Handles a new WebSocket connection.
    /// </summary>
    public async Task HandleConnectionAsync(System.Net.WebSockets.WebSocket webSocket, string clientId)
    {
        // Check connection limit
        if (_clients.Count >= _maxConnections)
        {
            _logger.Warning("Connection limit reached ({MaxConnections}). Rejecting client {ClientId}", _maxConnections, clientId);

            try
            {
                await webSocket.CloseAsync(
                    WebSocketCloseStatus.PolicyViolation,
                    $"Connection limit reached ({_maxConnections})",
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error closing rejected client {ClientId}", clientId);
            }

            return;
        }

        _logger.Information("Client {ClientId} connected ({CurrentCount}/{MaxConnections})", 
            clientId, _clients.Count + 1, _maxConnections);

        // Add to client list
        _clients.TryAdd(clientId, webSocket);

        // Create rate limiter for this client
        _rateLimiters.TryAdd(clientId, new RateLimiter(MaxCommandsPerSecond, CommandRefillIntervalMs));

        try
        {
            // Send current aircraft status if connected
            if (_orchestrator.IsAircraftConnected)
            {
                var connectMessage = MessageBuilder.CreateAircraftConnected(
                    _orchestrator.CurrentAircraftType!.Value,
                    _orchestrator.CurrentAircraftName!);

                await SendToClientAsync(clientId, connectMessage);
            }

            // Start receive loop for this client
            await ReceiveLoopAsync(webSocket, clientId);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error handling client {ClientId}", clientId);
        }
        finally
        {
            // Clean up
            _clients.TryRemove(clientId, out _);
            _rateLimiters.TryRemove(clientId, out _);

            if (webSocket.State == WebSocketState.Open)
            {
                await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Connection closed", CancellationToken.None);
            }

            _logger.Information("Client {ClientId} disconnected ({CurrentCount}/{MaxConnections})", 
                clientId, _clients.Count, _maxConnections);
        }
    }

    private async Task ReceiveLoopAsync(System.Net.WebSockets.WebSocket webSocket, string clientId)
    {
        var buffer = new byte[64 * 1024]; // 64KB buffer

        try
        {
            while (webSocket.State == WebSocketState.Open && !_disposeCts.Token.IsCancellationRequested)
            {
                WebSocketReceiveResult result;

                try
                {
                    result = await webSocket.ReceiveAsync(buffer, _disposeCts.Token);
                }
                catch (WebSocketException ex) when (ex.WebSocketErrorCode == WebSocketError.ConnectionClosedPrematurely)
                {
                    _logger.Information("Client {ClientId} connection closed prematurely", clientId);
                    break;
                }
                catch (OperationCanceledException)
                {
                    _logger.Debug("Receive loop cancelled for client {ClientId}", clientId);
                    break;
                }

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    _logger.Information("Client {ClientId} initiated close. Status: {CloseStatus}, Description: {CloseDescription}", 
                        clientId, result.CloseStatus, result.CloseStatusDescription);
                    break;
                }

                if (result.MessageType == WebSocketMessageType.Binary)
                {
                    // Validate message size
                    if (result.Count > buffer.Length)
                    {
                        _logger.Warning("Message from {ClientId} exceeds buffer size: {Size} bytes", clientId, result.Count);

                        var errorMessage = MessageBuilder.CreateError(
                            "MESSAGE_TOO_LARGE",
                            $"Message size {result.Count} bytes exceeds maximum of {buffer.Length} bytes");

                        await SendToClientAsync(clientId, errorMessage);
                        continue;
                    }

                    var messageData = buffer.AsMemory(0, result.Count).ToArray();
                    await HandleClientMessageAsync(clientId, messageData);
                }
                else if (result.MessageType == WebSocketMessageType.Text)
                {
                    _logger.Warning("Client {ClientId} sent text message. Only binary messages supported.", clientId);

                    var errorMessage = MessageBuilder.CreateError(
                        "INVALID_MESSAGE_TYPE",
                        "Only binary (MessagePack) messages are supported");

                    await SendToClientAsync(clientId, errorMessage);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected error in receive loop for client {ClientId}", clientId);
        }
    }

    private async Task HandleClientMessageAsync(string clientId, byte[] data)
    {
        try
        {
            // Validate message data
            if (data == null || data.Length == 0)
            {
                _logger.Warning("Empty message received from {ClientId}", clientId);

                var errorMessage = MessageBuilder.CreateError(
                    "EMPTY_MESSAGE",
                    "Message data is empty");

                await SendToClientAsync(clientId, errorMessage);
                return;
            }

            FlightBridgeMessage message;

            try
            {
                message = MessagePackSerializer.Deserialize<FlightBridgeMessage>(data);
            }
            catch (MessagePackSerializationException ex)
            {
                _logger.Error(ex, "Invalid MessagePack data from {ClientId}. Data length: {Length}", clientId, data.Length);

                var errorMessage = MessageBuilder.CreateError(
                    "INVALID_MESSAGE_FORMAT",
                    "Invalid message format. Expected MessagePack binary data.");

                await SendToClientAsync(clientId, errorMessage);
                return;
            }

            // Validate protocol version
            if (message.ProtocolVersion != 1)
            {
                _logger.Warning("Unsupported protocol version {Version} from {ClientId}", message.ProtocolVersion, clientId);

                var errorMessage = MessageBuilder.CreateError(
                    "UNSUPPORTED_PROTOCOL_VERSION",
                    $"Protocol version {message.ProtocolVersion} is not supported. Expected version 1.");

                await SendToClientAsync(clientId, errorMessage);
                return;
            }

            _logger.Debug("Received {MessageType} from {ClientId} (Seq: {Sequence})", 
                message.MessageType, clientId, message.Sequence);

            switch (message.MessageType)
            {
                case MessageType.SendEvent:
                    await HandleSendEventAsync(clientId, message);
                    break;

                case MessageType.GetStatus:
                    await HandleGetStatusAsync(clientId);
                    break;

                case MessageType.Subscribe:
                    // TODO: Implement subscription management
                    _logger.Debug("Subscribe not yet implemented");

                    var notImplMessage = MessageBuilder.CreateError(
                        "NOT_IMPLEMENTED",
                        "Subscription management is not yet implemented");

                    await SendToClientAsync(clientId, notImplMessage);
                    break;

                case MessageType.Unsubscribe:
                    // TODO: Implement subscription management
                    _logger.Debug("Unsubscribe not yet implemented");

                    var notImplMessage2 = MessageBuilder.CreateError(
                        "NOT_IMPLEMENTED",
                        "Subscription management is not yet implemented");

                    await SendToClientAsync(clientId, notImplMessage2);
                    break;

                default:
                    _logger.Warning("Unknown message type {MessageType} from {ClientId}", 
                        message.MessageType, clientId);

                    var unknownMessage = MessageBuilder.CreateError(
                        "UNKNOWN_MESSAGE_TYPE",
                        $"Message type '{message.MessageType}' is not recognized");

                    await SendToClientAsync(clientId, unknownMessage);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected error processing message from {ClientId}", clientId);

            try
            {
                var errorMessage = MessageBuilder.CreateError(
                    "INTERNAL_ERROR",
                    "An internal server error occurred while processing your message");

                await SendToClientAsync(clientId, errorMessage);
            }
            catch (Exception sendEx)
            {
                _logger.Error(sendEx, "Failed to send error message to {ClientId}", clientId);
            }
        }
    }

    private async Task HandleSendEventAsync(string clientId, FlightBridgeMessage message)
    {
        if (message.Payload == null || message.Payload.Length == 0)
        {
            _logger.Warning("SendEvent from {ClientId} has no payload", clientId);

            var errorMessage = MessageBuilder.CreateError(
                "MISSING_PAYLOAD",
                "SendEvent message requires a payload");

            await SendToClientAsync(clientId, errorMessage);
            return;
        }

        // Validate aircraft type
        if (message.Aircraft == AircraftType.Unknown)
        {
            _logger.Warning("SendEvent from {ClientId} has Unknown aircraft type", clientId);

            var errorMessage = MessageBuilder.CreateError(
                "INVALID_AIRCRAFT",
                "Aircraft type must be specified (cannot be Unknown)");

            await SendToClientAsync(clientId, errorMessage);
            return;
        }

        // Check rate limit
        if (_rateLimiters.TryGetValue(clientId, out var rateLimiter))
        {
            if (!rateLimiter.TryConsume())
            {
                _logger.Warning("Rate limit exceeded for client {ClientId}. Available tokens: {Tokens}", 
                    clientId, rateLimiter.AvailableTokens);

                var errorMessage = MessageBuilder.CreateError(
                    "RATE_LIMIT_EXCEEDED",
                    $"Command rate limit exceeded. Maximum {MaxCommandsPerSecond} commands per second.",
                    $"Available tokens: {rateLimiter.AvailableTokens}");

                await SendToClientAsync(clientId, errorMessage);
                return;
            }
        }

        try
        {
            SendEventPayload payload;

            try
            {
                payload = MessagePackSerializer.Deserialize<SendEventPayload>(message.Payload);
            }
            catch (MessagePackSerializationException ex)
            {
                _logger.Error(ex, "Invalid SendEvent payload from {ClientId}", clientId);

                var errorMessage = MessageBuilder.CreateError(
                    "INVALID_PAYLOAD",
                    "SendEvent payload is malformed");

                await SendToClientAsync(clientId, errorMessage);
                return;
            }

            // Validate event ID (basic sanity check - not zero)
            if (payload.EventId == 0)
            {
                _logger.Warning("SendEvent from {ClientId} has invalid event ID: 0", clientId);

                var errorMessage = MessageBuilder.CreateError(
                    "INVALID_EVENT_ID",
                    "Event ID cannot be zero");

                await SendToClientAsync(clientId, errorMessage);
                return;
            }

            // Send to orchestrator (it validates aircraft is active)
            await _orchestrator.SendEventAsync(message.Aircraft, payload.EventId, payload.Parameter);

            _logger.Debug("Event {EventId} sent to {Aircraft} for client {ClientId} (Param: {Parameter})", 
                payload.EventId, message.Aircraft, clientId, payload.Parameter);
        }
        catch (InvalidOperationException ex)
        {
            _logger.Warning(ex, "Failed to send event from {ClientId}", clientId);

            var errorMessage = MessageBuilder.CreateError(
                "AIRCRAFT_NOT_CONNECTED",
                ex.Message);

            await SendToClientAsync(clientId, errorMessage);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected error sending event from {ClientId}", clientId);

            var errorMessage = MessageBuilder.CreateError(
                "EVENT_SEND_FAILED",
                "Failed to send event to aircraft");

            await SendToClientAsync(clientId, errorMessage);
        }
    }

    private async Task HandleGetStatusAsync(string clientId)
    {
        try
        {
            var statusMessage = MessageBuilder.CreateStatus(
                _orchestrator.CurrentAircraftType ?? AircraftType.Unknown,
                _orchestrator.CurrentAircraftName,
                _orchestrator.IsAircraftConnected,
                _clients.Count,
                0); // TODO: Track server uptime

            await SendToClientAsync(clientId, statusMessage);

            _logger.Debug("Status sent to client {ClientId}", clientId);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error sending status to client {ClientId}", clientId);

            var errorMessage = MessageBuilder.CreateError(
                "STATUS_FAILED",
                "Failed to retrieve server status");

            await SendToClientAsync(clientId, errorMessage);
        }
    }

    /// <summary>
    /// Broadcasts aircraft connected to all clients.
    /// </summary>
    private async void OnAircraftConnected(object? sender, AircraftConnectedEventArgs e)
    {
        _logger.Information("Broadcasting AircraftConnected to {Count} clients", _clients.Count);

        var message = MessageBuilder.CreateAircraftConnected(e.AircraftType, e.AircraftName);
        await BroadcastAsync(message);
    }

    /// <summary>
    /// Broadcasts aircraft disconnected to all clients.
    /// </summary>
    private async void OnAircraftDisconnected(object? sender, AircraftDisconnectedEventArgs e)
    {
        _logger.Information("Broadcasting AircraftDisconnected to {Count} clients", _clients.Count);

        var message = MessageBuilder.CreateAircraftDisconnected(e.AircraftType, e.Reason);
        await BroadcastAsync(message);
    }

    /// <summary>
    /// Broadcasts aircraft data to all clients.
    /// </summary>
    private async void OnAircraftDataReceived(object? sender, AircraftDataReceivedEventArgs e)
    {
        if (!_orchestrator.CurrentAircraftType.HasValue)
        {
            return;
        }

        var message = MessageBuilder.CreateAircraftData(
            _orchestrator.CurrentAircraftType.Value,
            e.Data);

        await BroadcastAsync(message);
    }

    private async Task BroadcastAsync(FlightBridgeMessage message)
    {
        if (_clients.Count == 0)
        {
            _logger.Debug("No clients connected, skipping broadcast");
            return;
        }

        try
        {
            var data = MessagePackSerializer.Serialize(message);

            var tasks = _clients.Select(kvp => SendToClientInternalAsync(kvp.Key, kvp.Value, data));
            await Task.WhenAll(tasks);

            _logger.Debug("Broadcast {MessageType} to {Count} clients", message.MessageType, _clients.Count);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error during broadcast of {MessageType}", message.MessageType);
        }
    }

    private async Task SendToClientAsync(string clientId, FlightBridgeMessage message)
    {
        if (!_clients.TryGetValue(clientId, out var webSocket))
        {
            _logger.Warning("Cannot send to client {ClientId}, not found in client list", clientId);
            return;
        }

        try
        {
            var data = MessagePackSerializer.Serialize(message);
            await SendToClientInternalAsync(clientId, webSocket, data);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error serializing message for client {ClientId}", clientId);
        }
    }

    private async Task SendToClientInternalAsync(string clientId, System.Net.WebSockets.WebSocket webSocket, byte[] data)
    {
        try
        {
            if (webSocket.State == WebSocketState.Open)
            {
                await webSocket.SendAsync(data, WebSocketMessageType.Binary, true, _disposeCts.Token);
            }
            else
            {
                _logger.Warning("Cannot send to client {ClientId}, WebSocket state is {State}", 
                    clientId, webSocket.State);

                // Remove client if connection is not open
                _clients.TryRemove(clientId, out _);
                _rateLimiters.TryRemove(clientId, out _);
            }
        }
        catch (WebSocketException ex)
        {
            _logger.Error(ex, "WebSocket error sending to client {ClientId}. Error code: {ErrorCode}", 
                clientId, ex.WebSocketErrorCode);

            // Remove client on WebSocket failure
            _clients.TryRemove(clientId, out _);
            _rateLimiters.TryRemove(clientId, out _);
        }
        catch (OperationCanceledException)
        {
            _logger.Debug("Send operation cancelled for client {ClientId}", clientId);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Unexpected error sending to client {ClientId}", clientId);

            // Remove client on send failure
            _clients.TryRemove(clientId, out _);
            _rateLimiters.TryRemove(clientId, out _);
        }
    }

    /// <summary>
    /// Heartbeat loop that sends periodic heartbeat messages to all connected clients.
    /// </summary>
    private async Task HeartbeatLoopAsync(CancellationToken cancellationToken)
    {
        _logger.Information("Heartbeat loop started");

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(HeartbeatIntervalSeconds), cancellationToken);

                if (_clients.Count > 0)
                {
                    _logger.Debug("Sending heartbeat to {Count} client(s)", _clients.Count);

                    var currentAircraft = _orchestrator.CurrentAircraftType ?? AircraftType.Unknown;
                    var heartbeatMessage = MessageBuilder.CreateHeartbeat(currentAircraft);

                    await BroadcastAsync(heartbeatMessage);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.Information("Heartbeat loop cancelled");
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error in heartbeat loop");
        }
    }

    public async ValueTask DisposeAsync()
    {
        _logger.Information("Disposing WebSocket handler...");

        _disposeCts.Cancel();

        // Wait for heartbeat task to finish
        if (_heartbeatTask != null)
        {
            try
            {
                await _heartbeatTask;
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error waiting for heartbeat task");
            }
        }

        // Unsubscribe from orchestrator
        _orchestrator.AircraftConnected -= OnAircraftConnected;
        _orchestrator.AircraftDisconnected -= OnAircraftDisconnected;
        _orchestrator.AircraftDataReceived -= OnAircraftDataReceived;

        // Close all client connections
        var closeTasks = _clients.Select(async kvp =>
        {
            try
            {
                if (kvp.Value.State == WebSocketState.Open)
                {
                    await kvp.Value.CloseAsync(WebSocketCloseStatus.NormalClosure, "Server shutdown", CancellationToken.None);
                }
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Error closing client {ClientId}", kvp.Key);
            }
        });

        await Task.WhenAll(closeTasks);

        _clients.Clear();
        _rateLimiters.Clear();
        _disposeCts.Dispose();

        _logger.Information("✓ WebSocket handler disposed");
    }
}
