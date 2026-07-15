using FlightBridge.Common.Enums;
using FlightBridge.Common.Interfaces;
using Serilog;

namespace FlightBridge.Core.Orchestration;

/// <summary>
/// Event args for aircraft connection status changes.
/// </summary>
public sealed class AircraftConnectedEventArgs : EventArgs
{
    public AircraftType AircraftType { get; }
    public string AircraftName { get; }
    public DateTimeOffset Timestamp { get; }

    public AircraftConnectedEventArgs(AircraftType aircraftType, string aircraftName)
    {
        AircraftType = aircraftType;
        AircraftName = aircraftName;
        Timestamp = DateTimeOffset.UtcNow;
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

    public AircraftDisconnectedEventArgs(AircraftType aircraftType, string reason)
    {
        AircraftType = aircraftType;
        Reason = reason;
        Timestamp = DateTimeOffset.UtcNow;
    }
}

/// <summary>
/// Orchestrates aircraft modules, ensuring only ONE aircraft is active at a time.
/// This is the core of the single-aircraft pattern.
/// </summary>
public sealed class AircraftOrchestrator : IAsyncDisposable
{
    private readonly Serilog.ILogger _logger;
    private readonly List<IAircraftModule> _availableModules;

    // ✅ KEY: Single active aircraft field - only ONE at a time!
    private IAircraftModule? _activeAircraft;

    private readonly CancellationTokenSource _disposeCts = new();

    /// <summary>
    /// Gets the currently active aircraft type, or null if no aircraft is connected.
    /// </summary>
    public AircraftType? CurrentAircraftType => _activeAircraft?.AircraftType;

    /// <summary>
    /// Gets the currently active aircraft name, or null if no aircraft is connected.
    /// </summary>
    public string? CurrentAircraftName => _activeAircraft?.AircraftName;

    /// <summary>
    /// Indicates whether an aircraft is currently connected.
    /// </summary>
    public bool IsAircraftConnected => _activeAircraft != null && _activeAircraft.IsConnected;

    /// <summary>
    /// Raised when an aircraft successfully connects.
    /// </summary>
    public event EventHandler<AircraftConnectedEventArgs>? AircraftConnected;

    /// <summary>
    /// Raised when the active aircraft disconnects.
    /// </summary>
    public event EventHandler<AircraftDisconnectedEventArgs>? AircraftDisconnected;

    /// <summary>
    /// Raised when data is received from the active aircraft.
    /// </summary>
    public event EventHandler<AircraftDataReceivedEventArgs>? AircraftDataReceived;

    public AircraftOrchestrator(Serilog.ILogger logger, IEnumerable<IAircraftModule> modules)
    {
        _logger = logger;
        _availableModules = modules.ToList();

        _logger.Information("Aircraft Orchestrator initialized with {Count} modules", _availableModules.Count);
        foreach (var module in _availableModules)
        {
            _logger.Information("  - {AircraftName} ({AircraftType})", module.AircraftName, module.AircraftType);
        }
    }

    /// <summary>
    /// Attempts to detect and connect to the first available aircraft.
    /// Returns the aircraft type if successful, Unknown if none found.
    /// </summary>
    public async Task<AircraftType> DetectAndConnectAsync(CancellationToken cancellationToken = default)
    {
        _logger.Information("Scanning for available aircraft...");

        // Try each module in order - first to connect wins!
        foreach (var module in _availableModules)
        {
            try
            {
                _logger.Information("Attempting to connect to {AircraftName}...", module.AircraftName);

                if (await module.TryConnectAsync(cancellationToken))
                {
                    // ✅ SUCCESS: Set as the ONE active aircraft
                    _activeAircraft = module;

                    _logger.Information("✓ Connected to {AircraftName} ({AircraftType})", 
                        module.AircraftName, module.AircraftType);

                    // Subscribe to data events
                    module.DataReceived += OnAircraftDataReceived;

                    // Start data streaming
                    await module.StartAsync(cancellationToken);

                    _logger.Information("✓ {AircraftName} data streaming started", module.AircraftName);

                    // Notify listeners that aircraft is connected
                    AircraftConnected?.Invoke(this, new AircraftConnectedEventArgs(
                        module.AircraftType, 
                        module.AircraftName));

                    return module.AircraftType;
                }
                else
                {
                    _logger.Debug("{AircraftName} not available", module.AircraftName);
                }
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Failed to connect to {AircraftName}", module.AircraftName);
            }
        }

        _logger.Information("No aircraft found");
        return AircraftType.Unknown;
    }

    /// <summary>
    /// Handles aircraft switch - disconnects current aircraft and detects new one.
    /// Called when SimConnect connection is lost or user loads different aircraft.
    /// </summary>
    public async Task HandleAircraftSwitchAsync(CancellationToken cancellationToken = default)
    {
        if (_activeAircraft != null)
        {
            _logger.Information("Handling aircraft switch - disconnecting {AircraftName}", 
                _activeAircraft.AircraftName);

            await DisconnectCurrentAircraftAsync("Aircraft switch");
        }

        // Try to detect and connect to new aircraft
        _logger.Information("Searching for new aircraft...");
        await DetectAndConnectAsync(cancellationToken);
    }

    /// <summary>
    /// Disconnects the currently active aircraft.
    /// </summary>
    public async Task DisconnectCurrentAircraftAsync(string reason)
    {
        if (_activeAircraft == null)
        {
            return;
        }

        var aircraftType = _activeAircraft.AircraftType;
        var aircraftName = _activeAircraft.AircraftName;

        _logger.Information("Disconnecting {AircraftName}. Reason: {Reason}", aircraftName, reason);

        try
        {
            // Unsubscribe from events
            _activeAircraft.DataReceived -= OnAircraftDataReceived;

            // Stop data streaming
            await _activeAircraft.StopAsync();

            // Dispose the module
            await _activeAircraft.DisposeAsync();
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Error while disconnecting {AircraftName}", aircraftName);
        }
        finally
        {
            // Clear the active aircraft reference
            _activeAircraft = null;

            _logger.Information("✓ {AircraftName} disconnected", aircraftName);

            // Notify listeners
            AircraftDisconnected?.Invoke(this, new AircraftDisconnectedEventArgs(aircraftType, reason));
        }
    }

    /// <summary>
    /// Sends an event/command to the currently active aircraft.
    /// </summary>
    public async Task SendEventAsync(uint eventId, uint parameter, CancellationToken cancellationToken = default)
    {
        if (_activeAircraft == null)
        {
            throw new InvalidOperationException("No aircraft is currently connected");
        }

        _logger.Debug("Sending event {EventId} with parameter {Parameter} to {AircraftName}", 
            eventId, parameter, _activeAircraft.AircraftName);

        await _activeAircraft.SendEventAsync(eventId, parameter);
    }

    /// <summary>
    /// Sends an event/command to a specific aircraft type.
    /// Validates that the specified aircraft is currently active.
    /// </summary>
    public async Task SendEventAsync(AircraftType aircraftType, uint eventId, uint parameter, 
        CancellationToken cancellationToken = default)
    {
        if (_activeAircraft == null)
        {
            throw new InvalidOperationException("No aircraft is currently connected");
        }

        if (_activeAircraft.AircraftType != aircraftType)
        {
            throw new InvalidOperationException(
                $"Requested aircraft {aircraftType} is not active. Current aircraft: {_activeAircraft.AircraftType}");
        }

        await SendEventAsync(eventId, parameter, cancellationToken);
    }

    /// <summary>
    /// Forwards data events from the active aircraft module to orchestrator listeners.
    /// </summary>
    private void OnAircraftDataReceived(object? sender, AircraftDataReceivedEventArgs e)
    {
        // Forward to orchestrator listeners
        AircraftDataReceived?.Invoke(this, e);
    }

    public async ValueTask DisposeAsync()
    {
        _logger.Information("Disposing Aircraft Orchestrator...");

        _disposeCts.Cancel();

        if (_activeAircraft != null)
        {
            await DisconnectCurrentAircraftAsync("Application shutdown");
        }

        _disposeCts.Dispose();

        _logger.Information("✓ Aircraft Orchestrator disposed");
    }
}
