using FlightBridge.Common.Enums;
using FlightBridge.Common.Interfaces;
using FlightBridge.Core.Native;
using Serilog;
using System.Runtime.InteropServices;

namespace FlightBridge.Core.Modules;

/// <summary>
/// Managed wrapper for the PMDG 737 native module.
/// </summary>
public sealed class Pmdg737Module : IAircraftModule
{
    private readonly Serilog.ILogger _logger;
    private IntPtr _nativeHandle;
    private Pmdg737Native.DataCallback? _dataCallback;
    private Pmdg737Native.ErrorCallback? _errorCallback;
    private bool _isDisposed;

    public string AircraftName => "PMDG 737";
    public AircraftType AircraftType => AircraftType.Pmdg737;
    public bool IsConnected { get; private set; }

    public event EventHandler<AircraftDataReceivedEventArgs>? DataReceived;

    public Pmdg737Module(Serilog.ILogger logger)
    {
        _logger = logger;

        // Keep delegates alive to prevent garbage collection
        _dataCallback = OnDataReceived;
        _errorCallback = OnErrorReceived;

        _nativeHandle = Pmdg737Native.InitPmdg737(_dataCallback, _errorCallback);

        if (_nativeHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException("Failed to initialize PMDG 737 native module");
        }

        _logger.Information("PMDG 737 module initialized");
    }

    public async Task<bool> TryConnectAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        try
        {
            _logger.Information("Attempting to connect to PMDG 737...");

            // Run connection attempt on thread pool to avoid blocking
            var connected = await Task.Run(() => Pmdg737Native.ConnectPmdg737(_nativeHandle), cancellationToken);

            IsConnected = connected;

            if (connected)
            {
                _logger.Information("Successfully connected to PMDG 737");
            }
            else
            {
                var error = Pmdg737Native.GetLastError(_nativeHandle);
                _logger.Warning("Failed to connect to PMDG 737: {Error}", error);
            }

            return connected;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Exception while connecting to PMDG 737");
            return false;
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        if (!IsConnected)
        {
            throw new InvalidOperationException("Cannot start: not connected to aircraft");
        }

        _logger.Information("Starting PMDG 737 data streaming...");

        var started = await Task.Run(() => Pmdg737Native.StartPmdg737(_nativeHandle), cancellationToken);

        if (!started)
        {
            var error = Pmdg737Native.GetLastError(_nativeHandle);
            throw new InvalidOperationException($"Failed to start PMDG 737 module: {error}");
        }

        _logger.Information("PMDG 737 data streaming started");
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        _logger.Information("Stopping PMDG 737 data streaming...");

        await Task.Run(() => Pmdg737Native.StopPmdg737(_nativeHandle), cancellationToken);

        _logger.Information("PMDG 737 data streaming stopped");
    }

    public async Task SendEventAsync(uint eventId, uint parameter)
    {
        ThrowIfDisposed();

        if (!IsConnected)
        {
            throw new InvalidOperationException("Cannot send event: not connected to aircraft");
        }

        var success = await Task.Run(() => Pmdg737Native.SendEvent(_nativeHandle, eventId, parameter));

        if (!success)
        {
            var error = Pmdg737Native.GetLastError(_nativeHandle);
            _logger.Warning("Failed to send event {EventId}: {Error}", eventId, error);
            throw new InvalidOperationException($"Failed to send event: {error}");
        }

        _logger.Debug("Sent event {EventId} with parameter {Parameter}", eventId, parameter);
    }

    private void OnDataReceived(IntPtr data, UIntPtr length)
    {
        try
        {
            // Marshal native data to managed byte array
            var dataLength = (int)length;
            var managedData = new byte[dataLength];
            Marshal.Copy(data, managedData, 0, dataLength);

            // Raise event on thread pool to avoid blocking native thread
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    DataReceived?.Invoke(this, new AircraftDataReceivedEventArgs(managedData));
                }
                catch (Exception ex)
                {
                    _logger.Error(ex, "Exception in DataReceived event handler");
                }
            });
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Exception in OnDataReceived callback");
        }
    }

    private void OnErrorReceived(string error)
    {
        _logger.Error("Native module error: {Error}", error);
    }

    public async ValueTask DisposeAsync()
    {
        if (_isDisposed) return;

        _logger.Information("Disposing PMDG 737 module...");

        try
        {
            if (IsConnected)
            {
                await StopAsync();
            }

            if (_nativeHandle != IntPtr.Zero)
            {
                Pmdg737Native.DisposePmdg737(_nativeHandle);
                _nativeHandle = IntPtr.Zero;
            }

            // Clear delegates
            _dataCallback = null;
            _errorCallback = null;
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Exception during PMDG 737 module disposal");
        }
        finally
        {
            _isDisposed = true;
            _logger.Information("PMDG 737 module disposed");
        }
    }

    private void ThrowIfDisposed()
    {
        if (_isDisposed)
        {
            throw new ObjectDisposedException(nameof(Pmdg737Module));
        }
    }
}
