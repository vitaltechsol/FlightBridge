# Code Refactoring Summary: Single-Aircraft Generic Client Model

## Date
2025-01-XX

## Overview
Updated the FlightBridge codebase to fully implement the clarified architecture:
- **Server**: ONE active aircraft at a time (737 OR 777, never both)
- **Clients**: Generic, aircraft-agnostic connection pattern

## New Components Created

### 1. Core Orchestration Layer
**File**: `FlightBridge.Core/Orchestration/AircraftOrchestrator.cs`

**Purpose**: Manages the single active aircraft connection

**Key Features**:
- Enforces one-aircraft-at-a-time rule
- Auto-detection loop tries each module until one succeeds
- Handles aircraft switching (disconnects old, connects new)
- Forwards data events from active module to WebSocket layer
- Event-driven notifications: `AircraftConnected`, `AircraftDisconnected`, `AircraftDataReceived`

**Critical Fields**:
```csharp
private IAircraftModule? _activeAircraft;  // ✅ Single active aircraft
public AircraftType? CurrentAircraftType   // Null when no aircraft
public bool IsAircraftConnected            // true only when aircraft active
```

---

### 2. Protocol Payload Models
**File**: `FlightBridge.Common/Protocol/Payloads.cs`

**New Types**:
- `AircraftConnectedPayload` - Server tells clients which aircraft is active
- `AircraftDisconnectedPayload` - Server notifies aircraft disconnection
- `SendEventPayload` - Client sends commands to active aircraft
- `StatusPayload` - Server status response
- `ErrorPayload` - Error messages

All use MessagePack with integer keys for compact serialization.

---

### 3. Message Builder Helper
**File**: `FlightBridge.Common/Protocol/MessageBuilder.cs`

**Purpose**: Simplified API for creating protocol messages

**Key Methods**:
- `CreateAircraftConnected()` - Builds connection notification
- `CreateAircraftDisconnected()` - Builds disconnection notification  
- `CreateAircraftData()` - Wraps raw aircraft data in envelope
- `CreateStatus()` - Builds status response
- `CreateError()` - Builds error message
- `CreateHeartbeat()` - Builds keepalive message

Thread-safe sequence counter ensures message ordering.

---

### 4. WebSocket Handler
**File**: `FlightBridge.Core/WebSocket/WebSocketHandler.cs`

**Purpose**: Bridges orchestrator with WebSocket clients

**Responsibilities**:
- Manages connected client dictionary
- Subscribes to orchestrator events and broadcasts to clients
- Handles incoming client messages (SendEvent, GetStatus, etc.)
- Per-client receive loops with error handling
- Automatic cleanup on disconnection

**Flow**:
```
Orchestrator Events → WebSocketHandler → Broadcast to All Clients
Client Messages → WebSocketHandler → Orchestrator Validation → Execute
```

---

### 5. FlightBridge Server
**File**: `FlightBridge.Core/FlightBridgeServer.cs`

**Purpose**: Main server that ties everything together

**What it does**:
- Creates `AircraftOrchestrator` with available modules
- Creates `WebSocketHandler` linked to orchestrator
- Configures ASP.NET Core Kestrel server with WebSocket middleware
- Maps `/flightbridge` endpoint
- Auto-detects aircraft on startup (if configured)
- Manages startup/shutdown lifecycle

**Endpoint**: `ws://localhost:9000/flightbridge`

---

### 6. Generic SDK Client
**File**: `FlightBridge.SDK/FlightBridgeClient.cs`

**Purpose**: Client library for consuming FlightBridge

**✅ Key Design Principle**: Aircraft-agnostic connection!

**Connection Pattern**:
```csharp
// ✅ Generic connection - no aircraft type specified
await client.ConnectAsync("ws://localhost:9000/flightbridge");

// ✅ Server tells client which aircraft is active
client.AircraftConnected += (sender, e) => {
	Console.WriteLine($"Now flying: {e.AircraftType}");
};

// ✅ Same WebSocket connection for any aircraft
client.AircraftDataReceived += (sender, e) => {
	// e.AircraftType tells you which aircraft sent this data
};
```

**Critical Field**:
```csharp
private AircraftType? _currentAircraft;  // Set by server notifications
public bool IsAircraftConnected => _currentAircraft.HasValue && ...
```

**Methods**:
- `ConnectAsync(uri)` - Generic connection, no aircraft specified
- `SendEventAsync(eventId, param)` - Sends to current aircraft
- `SendEventAsync(aircraftType, eventId, param)` - Validates aircraft before sending
- `DisconnectAsync()` - Clean disconnect

**Events**:
- `AircraftConnected` - Server notified us which aircraft is active
- `AircraftDisconnected` - Active aircraft disconnected
- `AircraftDataReceived` - Generic data from any aircraft
- `ErrorReceived` - Server errors

---

### 7. Example Client
**File**: `FlightBridge.Examples/Program.cs`

**Purpose**: Demonstrates the generic client pattern

**Shows**:
- Single `ConnectAsync()` call without aircraft knowledge
- Generic event handlers for any aircraft
- Status queries
- Command sending with current aircraft validation

---

## Updated Files

### Project Configuration
**File**: `FlightBridge.Core/FlightBridge.Core.csproj`

**Change**: Switch to `Microsoft.NET.Sdk.Web` to enable ASP.NET Core WebSocket support

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
	<OutputType>Library</OutputType>  <!-- Still a library, not an executable -->
  </PropertyGroup>
</Project>
```

### Type Disambiguation
**Files**: All Core layer files with `ILogger` or `ConfigurationManager`

**Issue**: ASP.NET Core brings in `Microsoft.Extensions.Logging.ILogger` and `Microsoft.Extensions.Configuration.ConfigurationManager`, causing ambiguity with our types

**Solution**: Use fully-qualified type names:
- `Serilog.ILogger` instead of `ILogger`
- `FlightBridge.Core.Configuration.ConfigurationManager` instead of `ConfigurationManager`

**Files Updated**:
- `FlightBridge.Core/FlightBridgeServer.cs`
- `FlightBridge.Core/WebSocket/WebSocketHandler.cs`
- `FlightBridge.Core/Orchestration/AircraftOrchestrator.cs`
- `FlightBridge.Core/Modules/Pmdg737Module.cs`
- `FlightBridge.Core/Logging/LoggingConfiguration.cs`

---

## Architecture Enforcement

### Server-Side: Single Active Aircraft

**Before** (implicit):
```csharp
// Unclear if multiple aircraft could be active
List<IAircraftModule> modules;
```

**After** (explicit):
```csharp
// ✅ ENFORCES one aircraft at a time
private IAircraftModule? _activeAircraft;

public async Task<AircraftType> DetectAndConnectAsync() {
	foreach (var module in _availableModules) {
		if (await module.TryConnectAsync()) {
			_activeAircraft = module;  // ✅ Only ONE wins
			return module.AircraftType;
		}
	}
}
```

### Client-Side: Generic Connection

**Before** (hypothetical bad pattern):
```csharp
// ❌ WRONG: Aircraft-specific connection
await pmdg737Client.ConnectAsync();
await pmdg777Client.ConnectAsync();
```

**After** (correct generic pattern):
```csharp
// ✅ CORRECT: One generic connection
await client.ConnectAsync("ws://localhost:9000/flightbridge");

// Server tells us which aircraft is active via events
client.AircraftConnected += (_, e) => {
	CurrentAircraft = e.AircraftType;  // Server-driven state
};
```

---

## Data Flow

### Aircraft Connection Flow
```
1. User loads PMDG 737 in simulator
2. AircraftOrchestrator.DetectAndConnectAsync() polls modules
3. Pmdg737Module.TryConnectAsync() succeeds
4. Orchestrator sets _activeAircraft = module
5. Orchestrator raises AircraftConnected event
6. WebSocketHandler broadcasts AircraftConnected to all clients
7. Clients update their CurrentAircraft field
```

### Data Streaming Flow
```
1. SimConnect dispatches data to native DLL callback
2. Native DLL copies data to byte[] and calls managed callback
3. Pmdg737Module raises DataReceived event
4. Orchestrator forwards event to listeners
5. WebSocketHandler wraps data in FlightBridgeMessage
6. Broadcasts MessagePack binary to all clients
7. Clients receive and raise AircraftDataReceived event
```

### Command Flow
```
1. Client calls SendEventAsync(eventId, param)
2. SDK validates IsAircraftConnected
3. Creates SendEventPayload message
4. Sends via WebSocket
5. WebSocketHandler receives and deserializes
6. Calls orchestrator.SendEventAsync(aircraft, eventId, param)
7. Orchestrator validates aircraft is active
8. Forwards to active module
9. Module calls native SendEvent()
10. Native calls SimConnect_TransmitClientEvent()
```

---

## Testing Status

### ✅ Compilation
- All managed projects build successfully
- No compilation errors
- Native C++ stub compiles (Phase 1 stub, not yet real PMDG SDK)

### ⏳ Runtime Testing Needed
- WebSocket server startup
- Client connection handshake
- Aircraft auto-detection loop
- Message serialization/deserialization
- Broadcast to multiple clients
- Aircraft switching scenario
- Error handling paths

---

## Next Steps

### Immediate (Phase 2)
1. Test server startup with orchestrator
2. Test client connection and status query
3. Test broadcast messaging
4. Add connection limit enforcement
5. Add rate limiting for commands

### Short-term (Phase 3-4)
1. Integrate real PMDG 737 SDK in native DLL
2. Map PMDG data structures to protocol payloads
3. Test with real simulator
4. Add PMDG 777 module

### Medium-term (Phase 5+)
1. Build WinUI app UI
2. Add subscription filtering
3. Add authentication
4. Performance testing
5. Documentation and samples

---

## Key Takeaways

### ✅ DO
- Connect clients generically to a single WebSocket endpoint
- Let the server notify which aircraft is active
- Use the same connection for any aircraft type
- Keep aircraft-specific logic in payload interpretation only
- Validate commands against the currently active aircraft

### ❌ DON'T
- Create aircraft-specific connection endpoints or client classes
- Assume multiple aircraft can be active simultaneously
- Let clients connect/disconnect for aircraft changes (server handles this)
- Hardcode aircraft types in connection logic
- Bypass orchestrator validation when sending commands

---

## Files Summary

**Created (9 files)**:
- `FlightBridge.Core/Orchestration/AircraftOrchestrator.cs`
- `FlightBridge.Core/WebSocket/WebSocketHandler.cs`
- `FlightBridge.Core/FlightBridgeServer.cs`
- `FlightBridge.Common/Protocol/Payloads.cs`
- `FlightBridge.Common/Protocol/MessageBuilder.cs`
- `FlightBridge.SDK/FlightBridgeClient.cs`
- `FlightBridge.Examples/Program.cs`
- `FlightBridge.Examples/FlightBridge.Examples.csproj`
- `docs/REFACTOR_SUMMARY.md` (this file)

**Modified (6 files)**:
- `FlightBridge.Core/FlightBridge.Core.csproj`
- `FlightBridge.Core/Logging/LoggingConfiguration.cs`
- `FlightBridge.Core/Modules/Pmdg737Module.cs`
- `FlightBridge.Core/FlightBridgeServer.cs`
- `FlightBridge.Core/WebSocket/WebSocketHandler.cs`
- `FlightBridge.Core/Orchestration/AircraftOrchestrator.cs`

**Unchanged (Interface contracts preserved)**:
- `FlightBridge.Common/Interfaces/IAircraftModule.cs`
- `FlightBridge.Common/Enums/AircraftType.cs`
- `FlightBridge.Common/Enums/MessageType.cs`
- `FlightBridge.Common/Protocol/FlightBridgeMessage.cs`

---

## Compliance with Architecture

✅ **Single Aircraft Connection Model**: Fully enforced in `AircraftOrchestrator`  
✅ **Generic Client Design**: Implemented in `FlightBridgeClient`  
✅ **MessagePack Protocol**: All payloads use MessagePack serialization  
✅ **Kestrel WebSocket Server**: Implemented in `FlightBridgeServer`  
✅ **Event-Driven Notifications**: `AircraftConnected`/`Disconnected` events  
✅ **Clean Separation**: Orchestrator ↔ WebSocket ↔ Clients architecture  

---

**Status**: ✅ Code fully refactored to match the clarified architecture  
**Build**: ✅ All managed projects compile successfully  
**Runtime**: ⏳ Ready for integration testing  
