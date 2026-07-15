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

    // Track all connected clients
    private readonly ConcurrentDictionary<string, System.Net.WebSockets.WebSocket> _clients = new();

    private readonly CancellationTokenSource _disposeCts = new();

    public int ConnectedClientCount => _clients.Count;

    public WebSocketHandler(Serilog.ILogger logger, AircraftOrchestrator orchestrator)
    {
        _logger = logger;
        _orchestrator = orchestrator;

        // Subscribe to orchestrator events
        _orchestrator.AircraftConnected += OnAircraftConnected;
        _orchestrator.AircraftDisconnected += OnAircraftDisconnected;
        _orchestrator.AircraftDataReceived += OnAircraftDataReceived;
    }

    /// <summary>
    /// Handles a new WebSocket connection.
    /// </summary>
    public async Task HandleConnectionAsync(System.Net.WebSockets.WebSocket webSocket, string clientId)
    {
        _logger.Information("Client {ClientId} connected", clientId);

        // Add to client list
        _clients.TryAdd(clientId, webSocket);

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

            if (webSocket.State == WebSocketState.Open)
            {
                await webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Connection closed", CancellationToken.None);
            }

            _logger.Information("Client {ClientId} disconnected", clientId);
        }
    }

    private async Task ReceiveLoopAsync(System.Net.WebSockets.WebSocket webSocket, string clientId)
    {
        var buffer = new byte[64 * 1024]; // 64KB buffer

        while (webSocket.State == WebSocketState.Open && !_disposeCts.Token.IsCancellationRequested)
        {
            var result = await webSocket.ReceiveAsync(buffer, _disposeCts.Token);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                break;
            }

            if (result.MessageType == WebSocketMessageType.Binary)
            {
                var messageData = buffer.AsMemory(0, result.Count).ToArray();
                await HandleClientMessageAsync(clientId, messageData);
            }
        }
    }

    private async Task HandleClientMessageAsync(string clientId, byte[] data)
    {
        try
        {
            var message = MessagePackSerializer.Deserialize<FlightBridgeMessage>(data);

            _logger.Debug("Received {MessageType} from {ClientId}", message.MessageType, clientId);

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
                    break;

                case MessageType.Unsubscribe:
                    // TODO: Implement subscription management
                    _logger.Debug("Unsubscribe not yet implemented");
                    break;

                default:
                    _logger.Warning("Unknown message type {MessageType} from {ClientId}", 
                        message.MessageType, clientId);
                    break;
            }
        }
        catch (MessagePackSerializationException ex)
        {
            _logger.Error(ex, "Invalid MessagePack data from {ClientId}", clientId);

            var errorMessage = MessageBuilder.CreateError(
                "INVALID_MESSAGE",
                "Invalid message format");

            await SendToClientAsync(clientId, errorMessage);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error processing message from {ClientId}", clientId);

            var errorMessage = MessageBuilder.CreateError(
                "INTERNAL_ERROR",
                "Internal server error");

            await SendToClientAsync(clientId, errorMessage);
        }
    }

    private async Task HandleSendEventAsync(string clientId, FlightBridgeMessage message)
    {
        if (message.Payload == null)
        {
            _logger.Warning("SendEvent from {ClientId} has no payload", clientId);
            return;
        }

        try
        {
            var payload = MessagePackSerializer.Deserialize<SendEventPayload>(message.Payload);

            // Send to orchestrator (it validates aircraft is active)
            await _orchestrator.SendEventAsync(message.Aircraft, payload.EventId, payload.Parameter);

            _logger.Debug("Event {EventId} sent to {Aircraft} for client {ClientId}", 
                payload.EventId, message.Aircraft, clientId);
        }
        catch (InvalidOperationException ex)
        {
            _logger.Warning(ex, "Failed to send event from {ClientId}", clientId);

            var errorMessage = MessageBuilder.CreateError(
                "AIRCRAFT_NOT_CONNECTED",
                ex.Message);

            await SendToClientAsync(clientId, errorMessage);
        }
    }

    private async Task HandleGetStatusAsync(string clientId)
    {
        var statusMessage = MessageBuilder.CreateStatus(
            _orchestrator.CurrentAircraftType ?? AircraftType.Unknown,
            _orchestrator.CurrentAircraftName,
            _orchestrator.IsAircraftConnected,
            _clients.Count,
            0); // TODO: Track server uptime

        await SendToClientAsync(clientId, statusMessage);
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
        var data = MessagePackSerializer.Serialize(message);

        var tasks = _clients.Select(kvp => SendToClientInternalAsync(kvp.Key, kvp.Value, data));
        await Task.WhenAll(tasks);
    }

    private async Task SendToClientAsync(string clientId, FlightBridgeMessage message)
    {
        if (_clients.TryGetValue(clientId, out var webSocket))
        {
            var data = MessagePackSerializer.Serialize(message);
            await SendToClientInternalAsync(clientId, webSocket, data);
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
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to send to client {ClientId}", clientId);

            // Remove client on send failure
            _clients.TryRemove(clientId, out _);
        }
    }

    public async ValueTask DisposeAsync()
    {
        _logger.Information("Disposing WebSocket handler...");

        _disposeCts.Cancel();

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
        _disposeCts.Dispose();

        _logger.Information("✓ WebSocket handler disposed");
    }
}
