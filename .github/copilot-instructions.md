# FlightBridge Architecture & Implementation Plan

## Project Overview

**FlightBridge** is a Windows application that bridges PMDG flight simulator aircraft (737, 777) with external applications via a WebSocket server using MessagePack protocol. It eliminates the need for developers to integrate with individual aircraft SDKs.

### Core Principles

1. **Single Aircraft Connection**: FlightBridge connects to **one aircraft at a time** (either 737 or 777, not both simultaneously)
2. **Generic Client Design**: Client applications connect to FlightBridge in a **generic, aircraft-agnostic way**
   - Same connection process regardless of aircraft type
   - Server notifies clients which aircraft is currently active
   - Clients don't need aircraft-specific logic for connection/disconnection
   - Aircraft-specific data is in the payload, but connection handling is universal

### Target Framework
- .NET 8
- WinUI 3
- Native C++ DLLs for aircraft integration
- ASP.NET Core Kestrel for WebSocket server

---

## Solution Structure

```
FlightBridge.sln
├── FlightBridge.Common/               (.NET 8 Class Library)
│   ├── Protocol definitions (MessagePack models)
│   ├── Enums (AircraftType, MessageType)
│   ├── Constants and shared types
│   └── Interface definitions
│
├── FlightBridge.Core/                 (.NET 8 Class Library)
│   ├── WebSocket server (Kestrel in-process)
│   ├── Aircraft module orchestration
│   ├── Message routing and serialization
│   ├── Client connection management
│   ├── Configuration management
│   └── Logging infrastructure
│
├── FlightBridge.App/                  (.NET 8 WinUI 3)
│   ├── Main window and UI
│   ├── Server control (start/stop)
│   ├── Connection status display
│   ├── Settings management
│   ├── Log viewer
│   └── System tray integration
│
├── FlightBridge.Aircrafts.Pmdg737/    (Native C++ DLL)
│   ├── PMDG 737 SDK integration
│   ├── SimConnect connection
│   ├── Data change detection
│   ├── Event dispatch
│   └── C-style export API for P/Invoke
│
├── FlightBridge.Aircrafts.Pmdg777/    (Native C++ DLL)
│   ├── PMDG 777 SDK integration
│   ├── SimConnect connection
│   ├── Data change detection
│   ├── Event dispatch
│   └── C-style export API for P/Invoke
│
└── FlightBridge.SDK/                  (.NET 8 Class Library)
	├── WebSocket client wrapper
	├── MessagePack serialization
	├── Strongly-typed API
	├── Auto-reconnection logic
	├── Event handlers
	└── Subscription management
```

---

## Architecture Decisions

### 1. C++ Aircraft Integration: Native DLLs with P/Invoke

**Decision**: Use **pure C++ DLLs** with C-style exports, NOT C++/CLI

**Rationale**:
- C++/CLI has limited .NET 8 support (primarily targets .NET Framework)
- Native DLLs provide full access to PMDG C++ SDKs
- P/Invoke is well-supported in modern .NET
- Avoids mixed-mode assembly complications

**Implementation Pattern**:

```cpp
// Native C++ DLL Export (Pmdg737Module.dll)
extern "C" {
	__declspec(dllexport) HANDLE InitPmdg737(
		void (*dataCallback)(const uint8_t* data, size_t length),
		void (*errorCallback)(const char* error));

	__declspec(dllexport) bool StartPmdg737(HANDLE handle);
	__declspec(dllexport) void StopPmdg737(HANDLE handle);
	__declspec(dllexport) bool SendEvent(HANDLE handle, uint32_t eventId, uint32_t param);
	__declspec(dllexport) void DisposePmdg737(HANDLE handle);
}
```

```csharp
// C# P/Invoke Wrapper (FlightBridge.Core)
internal static class Pmdg737Native
{
	[DllImport("Pmdg737Module.dll", CallingConvention = CallingConvention.Cdecl)]
	public static extern IntPtr InitPmdg737(
		[MarshalAs(UnmanagedType.FunctionPtr)] DataCallback dataCallback,
		[MarshalAs(UnmanagedType.FunctionPtr)] ErrorCallback errorCallback);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	public delegate void DataCallback(IntPtr data, UIntPtr length);

	[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
	public delegate void ErrorCallback([MarshalAs(UnmanagedType.LPStr)] string error);
}
```

### 2. WebSocket Server: ASP.NET Core Kestrel

**Decision**: Use **Kestrel hosted in-process** within FlightBridge.Core

**Rationale**:
- Battle-tested, high-performance WebSocket implementation
- Built-in middleware for authentication, CORS, logging
- Easy to configure and extend
- Supports multiple simultaneous connections efficiently

**Implementation**:

```csharp
// FlightBridge.Core
public class FlightBridgeServer
{
	private WebApplication? _app;

	public async Task StartAsync(ServerConfiguration config)
	{
		var builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			ContentRootPath = AppContext.BaseDirectory,
			WebRootPath = AppContext.BaseDirectory
		});

		builder.Services.AddSingleton<IAircraftOrchestrator, AircraftOrchestrator>();
		builder.WebHost.ConfigureKestrel(options =>
		{
			options.ListenAnyIP(config.Port);
		});

		_app = builder.Build();
		_app.UseWebSockets();
		_app.Map("/flightbridge", HandleWebSocketConnection);

		await _app.StartAsync();
	}

	private async Task HandleWebSocketConnection(HttpContext context)
	{
		if (context.WebSockets.IsWebSocketRequest)
		{
			using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
			await ProcessWebSocketMessagesAsync(webSocket);
		}
	}
}
```

### 3. Serialization Strategy: MessagePack in Core Layer

**Decision**: Keep C++ modules minimal; **MessagePack serialization happens in FlightBridge.Core**

**Rationale**:
- C++ modules only deal with raw PMDG structs and byte arrays
- Core controls protocol versioning and evolution
- Easier to add data transformations, filtering, compression
- Decouples aircraft implementation from wire protocol

**Data Flow**:
```
PMDG SDK (C structs) 
  → Native DLL (byte[] copy)
	→ FlightBridge.Core (deserialize → map → MessagePack serialize)
	  → WebSocket clients (MessagePack binary)
```

### 4. SimConnect Threading Model

**Implementation Requirements**:
- Each aircraft module runs **dedicated message pump thread**
- Uses `SimConnect_CallDispatch()` in loop
- Data callbacks marshal to ThreadPool for processing
- Proper cleanup on shutdown (dispose SimConnect handles)

```cpp
class Pmdg737Connection {
private:
	HANDLE hSimConnect;
	std::thread dispatchThread;
	std::atomic<bool> running;

	void DispatchLoop() {
		while (running) {
			SimConnect_CallDispatch(hSimConnect, DispatchProc, this);
			std::this_thread::sleep_for(std::chrono::milliseconds(10));
		}
	}

	static void CALLBACK DispatchProc(SIMCONNECT_RECV* pData, DWORD cbData, void* pContext);
};
```

### 5. Single Aircraft Connection Model

**Core Principle**: FlightBridge connects to **ONE aircraft at a time** (737 OR 777, never both)

**Aircraft Detection & Lifecycle**:

```csharp
public interface IAircraftModule
{
	string AircraftName { get; }
	AircraftType AircraftType { get; }

	Task<bool> TryConnectAsync(CancellationToken ct);
	Task StartAsync();
	Task StopAsync();

	event EventHandler<AircraftDataReceivedEventArgs> DataReceived;
	Task SendEventAsync(uint eventId, uint parameter);
}

// Core orchestrator manages single active aircraft
public class AircraftOrchestrator
{
	private IAircraftModule? _activeAircraft;

	// Poll modules, first to connect wins
	public async Task<AircraftType> DetectAndConnectAsync()
	{
		foreach (var module in _availableModules)
		{
			if (await module.TryConnectAsync())
			{
				_activeAircraft = module;
				await NotifyClientsAircraftConnected(module.AircraftType);
				return module.AircraftType;
			}
		}
		return AircraftType.Unknown;
	}

	// If aircraft changes (user loads different plane), disconnect old, connect new
	public async Task SwitchAircraftAsync()
	{
		if (_activeAircraft != null)
		{
			await _activeAircraft.StopAsync();
			await NotifyClientsAircraftDisconnected();
		}
		await DetectAndConnectAsync();
	}
}
```

**Client Perspective (Generic Connection)**:
1. Client connects to `ws://localhost:9000/flightbridge` **without knowing which aircraft**
2. Server sends `AircraftConnected` message with aircraft type
3. Client starts receiving `AircraftData` messages (payload is aircraft-specific, but envelope is generic)
4. If aircraft changes, server sends `AircraftDisconnected` then new `AircraftConnected`
5. Client doesn't need to reconnect - same WebSocket connection continues

**Example Client Flow**:
```csharp
// Client connects generically
await client.ConnectAsync("ws://localhost:9000");

// Server notifies which aircraft is active
client.AircraftConnected += (sender, e) => {
	Console.WriteLine($"Aircraft: {e.AircraftType}"); // "Pmdg737" or "Pmdg777"
};

// Client receives data - same event regardless of aircraft
client.AircraftDataReceived += (sender, e) => {
	// e.Aircraft tells you which type
	// e.Data contains aircraft-specific payload
};

// Client sends commands - aircraft type is in the message
await client.SendEventAsync(AircraftType.Pmdg737, eventId, param);
```

---

## Protocol Design

### Message Envelope

```csharp
[MessagePackObject]
public sealed class FlightBridgeMessage
{
	[Key(0)] public int ProtocolVersion { get; set; } = 1;
	[Key(1)] public AircraftType Aircraft { get; set; }
	[Key(2)] public MessageType MessageType { get; set; }
	[Key(3)] public long Sequence { get; set; }
	[Key(4)] public long TimestampUtc { get; set; } // Unix milliseconds
	[Key(5)] public byte[]? Payload { get; set; }
}
```

**Key Points**:
- Integer keys (0-5) for minimal binary size
- `TimestampUtc` helps clients detect stale data
- `Sequence` for ordering and duplicate detection
- `Payload` contains aircraft-specific MessagePack data

### Message Types

```csharp
public enum MessageType
{
	// Server → Client
	AircraftConnected = 0,
	AircraftDisconnected = 1,
	AircraftData = 2,
	Error = 3,
	Heartbeat = 4,

	// Client → Server
	SendEvent = 100,
	Subscribe = 101,
	Unsubscribe = 102,
	GetStatus = 103
}
```

### Aircraft Types

```csharp
public enum AircraftType
{
	Unknown = 0,
	Pmdg737 = 1,
	Pmdg777 = 2
}
```

---

## Configuration Management

### Settings Model

```csharp
public class FlightBridgeConfiguration
{
	public ServerSettings Server { get; set; } = new();
	public AircraftSettings Aircraft { get; set; } = new();
	public LoggingSettings Logging { get; set; } = new();
}

public class ServerSettings
{
	public int Port { get; set; } = 9000;
	public string[] AllowedOrigins { get; set; } = ["*"];
	public int MaxConnections { get; set; } = 10;
	public bool RequireAuthentication { get; set; } = false;
}

public class AircraftSettings
{
	public bool EnablePmdg737 { get; set; } = true;
	public bool EnablePmdg777 { get; set; } = true;
	public int DataUpdateRateMs { get; set; } = 100;
	public bool AutoDetectAircraft { get; set; } = true;
}

public class LoggingSettings
{
	public string Level { get; set; } = "Information";
	public int RetainDays { get; set; } = 7;
	public bool EnableFileLogging { get; set; } = true;
}
```

### Storage Location
- User settings: `%APPDATA%\FlightBridge\settings.json`
- Logs: `%APPDATA%\FlightBridge\logs\`
- Use `Microsoft.Extensions.Configuration` for loading

---

## Logging Strategy

### Framework: Serilog

**Configuration**:
```csharp
Log.Logger = new LoggerConfiguration()
	.MinimumLevel.Information()
	.MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
	.Enrich.FromLogContext()
	.WriteTo.File(
		Path.Combine(logPath, "flightbridge-.log"),
		rollingInterval: RollingInterval.Day,
		retainedFileCountLimit: 7,
		outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
	.WriteTo.InMemory() // For UI display
	.CreateLogger();
```

**Logging Contexts**:
- `SimConnect`: Connection, disconnection, errors
- `Aircraft`: Data reception, event sending
- `WebSocket`: Client connections, disconnections
- `Protocol`: Serialization errors, invalid messages

---

## Error Handling & Resilience

### Critical Scenarios

1. **SimConnect Disconnection**
   - Auto-reconnect with exponential backoff
   - Max retry attempts: 10
   - Notify clients of disconnection

2. **WebSocket Client Disconnection**
   - Remove from active client list
   - Clean up resources
   - Log disconnection reason

3. **Invalid Commands**
   - Validate event IDs against known ranges
   - Return error message to client
   - Log suspicious activity

4. **Rate Limiting**
   - Max 100 commands/second per client
   - Drop excessive messages with warning
   - Configurable limits

### Exception Handling Pattern

```csharp
try
{
	await ProcessMessageAsync(message);
}
catch (MessagePackSerializationException ex)
{
	_logger.LogError(ex, "Invalid MessagePack data from {ClientId}", clientId);
	await SendErrorAsync(client, "Invalid message format");
}
catch (SimConnectException ex)
{
	_logger.LogError(ex, "SimConnect error for event {EventId}", eventId);
	await SendErrorAsync(client, "Aircraft communication error");
}
catch (Exception ex)
{
	_logger.LogCritical(ex, "Unexpected error processing message");
	await SendErrorAsync(client, "Internal server error");
}
```

---

## SDK Design (FlightBridge.SDK)

### Design Philosophy: Generic, Aircraft-Agnostic Client

**Key Principle**: Clients connect **once** to FlightBridge and receive notifications about which aircraft is active. The same WebSocket connection works for all aircraft types.

### Public API

```csharp
public sealed class FlightBridgeClient : IAsyncDisposable
{
	// Generic connection - no aircraft type specified
	public Task ConnectAsync(string uri, CancellationToken ct = default);
	public Task DisconnectAsync();
	public bool IsConnected { get; }

	// Current aircraft state (set by server)
	public AircraftType? CurrentAircraft { get; }
	public bool IsAircraftConnected => CurrentAircraft.HasValue && CurrentAircraft != AircraftType.Unknown;

	// Generic events - work for any aircraft
	public event EventHandler<AircraftConnectedEventArgs>? AircraftConnected;
	public event EventHandler<AircraftDisconnectedEventArgs>? AircraftDisconnected;
	public event EventHandler<AircraftDataEventArgs>? AircraftDataReceived;
	public event EventHandler<ErrorEventArgs>? ErrorReceived;

	// Optional: Typed data events for convenience
	public event EventHandler<Pmdg737DataEventArgs>? Pmdg737DataReceived;
	public event EventHandler<Pmdg777DataEventArgs>? Pmdg777DataReceived;

	// Commands (aircraft type is part of the message, not the method)
	public Task SendEventAsync(AircraftType aircraft, uint eventId, uint parameter);
	public Task SubscribeAsync(AircraftType aircraft, params string[] dataFields);
	public Task UnsubscribeAsync(AircraftType aircraft);

	// Advanced
	public Task<FlightBridgeMessage> SendAndWaitAsync(
		FlightBridgeMessage request, 
		TimeSpan timeout);
}
```

### Usage Example

```csharp
await using var client = new FlightBridgeClient();

client.AircraftConnected += (_, e) => 
	Console.WriteLine($"Connected to {e.AircraftType}");

client.Pmdg737DataReceived += (_, e) => 
	Console.WriteLine($"Altitude: {e.Data.Altitude} ft");

await client.ConnectAsync("ws://localhost:9000");

// Send autopilot altitude command
await client.SendEventAsync(
	AircraftType.Pmdg737, 
	eventId: 0x6ABCD001, 
	parameter: 35000);
```

---

## Deployment Strategy

### Packaging: Self-Contained Publish

**Rationale**: Simpler distribution than MSIX for simulator enthusiasts

```xml
<PropertyGroup>
  <PublishSingleFile>true</PublishSingleFile>
  <IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>
  <SelfContained>true</SelfContained>
  <RuntimeIdentifier>win-x64</RuntimeIdentifier>
</PropertyGroup>
```

### Included Components
1. FlightBridge.App.exe (main executable)
2. FlightBridge.Core.dll
3. FlightBridge.Common.dll
4. Pmdg737Module.dll (native x64)
5. Pmdg777Module.dll (native x64)
6. SimConnect.dll (include MSFS/P3D version)
7. VC++ Runtime (Microsoft.VCLibs.x64.14.00 package)

### Installer Checklist
- Firewall rule for WebSocket port
- Desktop shortcut with aircraft icon
- Start menu entry
- Uninstaller with config cleanup option
- Optional: Auto-start with Windows

---

## Testing Strategy

### Unit Tests

**FlightBridge.Common**
- MessagePack serialization round-trip
- Enum validation
- Protocol versioning

**FlightBridge.Core**
- Aircraft module orchestration (mocked)
- Message routing logic
- Client connection management
- Configuration loading

**FlightBridge.SDK**
- WebSocket connection (mocked server)
- Reconnection logic
- Event sending
- Subscription management

### Integration Tests

**Native Module Integration**
- P/Invoke marshaling correctness
- Callback invocation
- Memory leak detection

**WebSocket Server**
- Multiple client connections
- Broadcast functionality
- Disconnect handling

### Manual Test Scenarios

1. **Simulator Not Running**
   - App starts without crash
   - Shows "Waiting for simulator" status
   - Connects when simulator starts

2. **Aircraft Change Mid-Flight**
   - Detects 737 → 777 switch
   - Disconnects old module
   - Connects new module
   - Notifies clients

3. **Multiple Clients**
   - All receive broadcasts
   - Individual commands work
   - Disconnect doesn't affect others

4. **Network Issues**
   - Client reconnection works
   - No memory leaks
   - Logs contain useful diagnostics

---

## Implementation Roadmap

### Phase 1: Foundation ✅ **COMPLETE**

**Goal**: Set up solution structure and validate C++/C# interop

**Status**: ✅ Complete
- ✅ All projects created in solution
- ✅ FlightBridge.Common with protocol definitions
- ✅ Native C++ DLL stub created
- ✅ P/Invoke wrapper implemented
- ✅ Serilog logging infrastructure
- ✅ Configuration loading working

**Deliverable**: ✅ Successful P/Invoke call from C# to C++ and back

---

### Phase 2: Core Services ✅ **COMPLETE**

**Goal**: Working WebSocket server that can broadcast messages

**Status**: ✅ Complete
- ✅ Kestrel WebSocket server in Core
- ✅ `IAircraftModule` interface
- ✅ `AircraftOrchestrator` for single-aircraft management
- ✅ MessagePack message routing
- ✅ Client connection tracking with limits
- ✅ Comprehensive error handling (16 error codes)
- ✅ Heartbeat mechanism (30s interval)
- ✅ Rate limiting (100 cmd/sec per client)
- ✅ Multi-client broadcast
- ✅ End-to-end testing validated

**Deliverable**: ✅ WebSocket server accepts connections, broadcasts messages, handles multiple clients

**Documentation**: See `docs/PHASE2_COMPLETE.md`

---

### Phase 3: PMDG 737 Integration 🔄 **IN PROGRESS**

**Goal**: Full PMDG 737 data flowing to WebSocket clients

**Tasks**:
1. Integrate PMDG 737 SDK into native DLL
2. Implement SimConnect connection logic
3. Set up data request and dispatch loop
4. Export C-style API for P/Invoke
5. Create managed wrapper in Core
6. Map PMDG data to protocol format
7. Test end-to-end: SimConnect → WebSocket

**Deliverable**: Real 737 data visible in test WebSocket client

---

### Phase 4: PMDG 777 Integration (Week 7)

**Goal**: Support second aircraft using same pattern

**Tasks**:
1. Clone 737 native module structure
2. Integrate PMDG 777 SDK
3. Implement 777-specific data mapping
4. Add to aircraft module registry
5. Test aircraft detection switching between 737/777

**Deliverable**: Both aircraft supported with auto-detection

---

### Phase 5: Event Commands (Week 8)

**Goal**: Bi-directional communication working

**Tasks**:
1. Implement event command parsing in Core
2. Add event sending to native modules
3. Build command validation and rate limiting
4. Add error responses for invalid commands
5. Test common events (autopilot, lights, switches)

**Deliverable**: Clients can control aircraft via commands

---

### Phase 6: WinUI 3 Application (Weeks 9-10)

**Goal**: User-friendly interface for configuration and monitoring

**Tasks**:
1. Design main window layout (status, logs, settings)
2. Implement server start/stop controls
3. Display connected clients list
4. Show aircraft connection status with icon
5. Build settings UI with validation
6. Create log viewer with filtering
7. Add system tray support

**Deliverable**: Polished desktop application

---

### Phase 7: SDK Development (Week 11)

**Goal**: NuGet package ready for developers

**Tasks**:
1. Complete FlightBridgeClient implementation
2. Add auto-reconnection logic
3. Create strongly-typed event args
4. Write XML documentation comments
5. Build example console application
6. Create README and usage guide
7. Package as NuGet

**Deliverable**: Published NuGet package

---

### Phase 8: Testing & Hardening (Week 12)

**Goal**: Production-ready reliability

**Tasks**:
1. Complete unit test suite
2. Run integration tests
3. Perform stress testing (100+ clients)
4. Test disconnection/reconnection scenarios
5. Validate memory leak absence
6. Security audit
7. Performance profiling

**Deliverable**: Stable beta release

---

### Phase 9: Documentation & Release (Week 13)

**Goal**: Public release

**Tasks**:
1. Write user manual
2. Create developer documentation
3. Record video tutorial
4. Build installer with all dependencies
5. Create GitHub repository with samples
6. Write release notes
7. Publish v1.0

**Deliverable**: Public release ready for flight sim community

---

## Dependencies & Prerequisites

### Required SDKs
- PMDG 737 SDK (from PMDG documentation)
- PMDG 777 SDK (from PMDG documentation)
- SimConnect SDK (from MSFS or P3D SDK)

### NuGet Packages

**FlightBridge.Common**
- `MessagePack` (2.5.x)

**FlightBridge.Core**
- `Microsoft.AspNetCore.App` (framework reference)
- `MessagePack` (2.5.x)
- `Serilog` (3.x)
- `Serilog.Sinks.File`
- `Serilog.Sinks.InMemory` (for UI display)
- `Microsoft.Extensions.Configuration.Json`

**FlightBridge.App**
- `Microsoft.WindowsAppSDK` (2.2.x)
- `Microsoft.Extensions.Hosting`
- `Serilog.Sinks.Debug`
- `CommunityToolkit.Mvvm` (for MVVM patterns)

**FlightBridge.SDK**
- `System.Net.WebSockets.Client`
- `MessagePack` (2.5.x)

### Native Dependencies
- Visual C++ 2022 Redistributable (x64)
- Windows 10 SDK (10.0.19041.0+)

---

## Performance Targets

| Metric | Target |
|--------|--------|
| **Latency** | < 50ms from SimConnect to WebSocket client |
| **Throughput** | Support 10+ simultaneous clients at 10Hz data rate |
| **Memory** | < 200MB baseline, < 50MB per connected client |
| **CPU** | < 5% on modern CPU (idle), < 15% (active with 10 clients) |
| **Startup** | < 3 seconds to ready state |

---

## Security Considerations

### Current Scope (v1.0)
- **No authentication** (local network only by default)
- **No encryption** (WebSocket, not WSS)
- **Firewall prompt** during installation

### Future Enhancements
- Optional API key authentication
- WSS (WebSocket Secure) support
- IP whitelist/blacklist
- Rate limiting per client IP
- Audit logging

---


## Coding Standards & Conventions

### General
- **Nullable reference types**: Enabled in all projects
- **C# version**: C# 12
- **Code style**: Follow .editorconfig (use Visual Studio defaults)
- **Async naming**: Suffix with `Async` (e.g., `ConnectAsync`)

### Naming Conventions
- Interfaces: `IAircraftModule`, `IWebSocketHandler`
- Async methods: `SendEventAsync`, `ConnectAsync`
- Private fields: `_camelCase`
- Constants: `PascalCase`
- Enums: Singular names (`AircraftType`, not `AircraftTypes`)

### Error Handling
- Use exceptions for exceptional cases only
- Return `Result<T>` or `bool` for expected failures
- Always log exceptions with context
- Never swallow exceptions silently

### Comments
- XML docs on all public APIs
- Inline comments only for complex logic
- Use `// TODO:` for future work
- Use `// PERF:` for performance-critical sections

---

## Success Criteria

### Minimum Viable Product (MVP)
✅ PMDG 737 data streaming via WebSocket  
✅ Basic event commands working  
✅ UI shows connection status  
✅ Single-file installer  
✅ C# SDK as NuGet package  

### Full v1.0 Release
✅ PMDG 737 + 777 support  
✅ Auto-detection of aircraft  
✅ Stable with 10+ simultaneous clients  
✅ Comprehensive error handling  
✅ Documentation and samples  
✅ Installer with all dependencies  

---

## Resources & References

### Documentation
- [PMDG SDK Documentation](https://www.precisionmanuals.com/pages/sdk) (when available)
- [SimConnect SDK](https://docs.flightsimulator.com/html/Programming_Tools/SimConnect/SimConnect_SDK.htm)
- [MessagePack Specification](https://msgpack.org/)
- [WebSocket Protocol (RFC 6455)](https://datatracker.ietf.org/doc/html/rfc6455)

### Sample Projects
- Look at existing SimConnect projects on GitHub
- Review WebSocket server implementations in .NET
- Study P/Invoke patterns for C++ interop

---

## Contact & Contributions

### Development Team
- Primary Developer: [Your Name]
- Repository: [GitHub URL when created]

### Issue Tracking
- Use GitHub Issues for bugs and feature requests
- Label convention: `bug`, `enhancement`, `aircraft-support`, `documentation`

### Pull Request Guidelines
- Follow existing code style
- Include unit tests for new features
- Update documentation
- Ensure all tests pass

---

*Last Updated: 2025*  
*FlightBridge Version: 1.0 (in development)*
