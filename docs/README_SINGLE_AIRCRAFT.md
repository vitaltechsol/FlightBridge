# Single Aircraft & Generic Client - Implementation Summary

**Date**: January 2025  
**Status**: Architecture Clarified ✅

---

## 🎯 Core Principle Established

**FlightBridge connects to ONE aircraft at a time.**  
**Clients connect generically and are notified which aircraft is active.**

---

## 📋 What Was Updated

### 1. Main Architecture Document
**File**: `.github/copilot-instructions.md`

**Changes**:
- Added "Core Principles" section at the top
- Replaced "Aircraft Detection Strategy" with "Single Aircraft Connection Model"
- Updated SDK design section with "Generic, Aircraft-Agnostic Client" philosophy
- Added code examples showing `AircraftOrchestrator` with single `_activeAircraft` field
- Included complete client perspective and usage examples

### 2. New Documentation Files Created

#### `docs/SINGLE_AIRCRAFT_PATTERN.md`
Comprehensive 400+ line guide covering:
- Architecture overview with diagrams
- Server implementation (`AircraftOrchestrator`)
- Client implementation (generic connection)
- Message flow scenarios (4 complete examples)
- SDK design patterns
- Example applications (C#, JavaScript)
- Benefits and rationale
- Implementation checklist

#### `docs/ARCHITECTURE_UPDATE_SINGLE_AIRCRAFT.md`
Summary of changes made:
- What was updated and why
- Key architectural decisions clarified
- DO vs. DON'T examples
- Benefits of the design
- Next steps for implementation

#### `docs/CONNECTION_PATTERN_VISUAL.md`
Visual diagrams showing:
- Correct vs. incorrect patterns
- Aircraft switching flow
- Message flow diagrams
- Code comparisons (correct vs. wrong)
- Summary diagrams

---

## 🔑 Key Implementation Points

### Server Side (FlightBridge.Core)

```csharp
public class AircraftOrchestrator
{
	// ✅ Single aircraft field - THE key to the pattern
	private IAircraftModule? _activeAircraft;

	// ✅ First to connect wins
	public async Task<AircraftType> DetectAndConnectAsync()
	{
		foreach (var module in _availableModules)
		{
			if (await module.TryConnectAsync())
			{
				_activeAircraft = module;  // Only one!
				await NotifyClientsAircraftConnected(module.AircraftType);
				return module.AircraftType;
			}
		}
		return AircraftType.Unknown;
	}

	// ✅ Clean disconnection before switching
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

### Client Side (FlightBridge.SDK)

```csharp
public sealed class FlightBridgeClient : IAsyncDisposable
{
	// ✅ Generic connection - no aircraft parameter
	public Task ConnectAsync(string uri, CancellationToken ct = default);

	// ✅ Server tells client which aircraft is active
	public AircraftType? CurrentAircraft { get; private set; }

	// ✅ Generic events - work for any aircraft
	public event EventHandler<AircraftConnectedEventArgs>? AircraftConnected;
	public event EventHandler<AircraftDisconnectedEventArgs>? AircraftDisconnected;
	public event EventHandler<AircraftDataEventArgs>? AircraftDataReceived;

	// ✅ Commands specify aircraft type in message
	public Task SendEventAsync(AircraftType aircraft, uint eventId, uint parameter);
}
```

### Protocol (FlightBridge.Common)

```csharp
[MessagePackObject]
public sealed class FlightBridgeMessage
{
	[Key(0)] public int ProtocolVersion { get; set; } = 1;
	[Key(1)] public AircraftType Aircraft { get; set; }  // ✅ In message
	[Key(2)] public MessageType MessageType { get; set; }
	[Key(3)] public long Sequence { get; set; }
	[Key(4)] public long TimestampUtc { get; set; }
	[Key(5)] public byte[]? Payload { get; set; }
}

public enum MessageType
{
	AircraftConnected = 0,     // ✅ Server → Client notification
	AircraftDisconnected = 1,  // ✅ Server → Client notification
	AircraftData = 2,          // ✅ Generic data envelope
	// ...
}
```

---

## ✅ DO: Generic Pattern

### Connection
```csharp
var client = new FlightBridgeClient();
await client.ConnectAsync("ws://localhost:9000/flightbridge");
// ✅ Generic endpoint, no aircraft specified
```

### Event Handling
```csharp
client.AircraftConnected += (s, e) => {
	Console.WriteLine($"Aircraft: {e.AircraftType}");
	// ✅ Server tells us which aircraft
};

client.AircraftDataReceived += (s, e) => {
	// ✅ Same event for all aircraft types
	switch (e.Aircraft)
	{
		case AircraftType.Pmdg737:
			// Handle 737 data
			break;
		case AircraftType.Pmdg777:
			// Handle 777 data
			break;
	}
};
```

### Sending Commands
```csharp
await client.SendEventAsync(
	AircraftType.Pmdg737,  // ✅ Aircraft type in message
	eventId: 0x12345,
	parameter: 100
);
```

---

## ❌ DON'T: Aircraft-Specific Pattern

### Connection (WRONG)
```csharp
// ❌ DON'T: Aircraft-specific methods
await client.ConnectTo737Async("ws://localhost:9000/737");
await client.ConnectTo777Async("ws://localhost:9000/777");

// ❌ DON'T: Multiple client instances
var client737 = new Pmdg737Client();
var client777 = new Pmdg777Client();
```

### Event Handling (WRONG)
```csharp
// ❌ DON'T: Aircraft-specific events only
client.Pmdg737DataReceived += (s, e) => { };
// What if aircraft changes to 777? ❌
```

### Server (WRONG)
```csharp
// ❌ DON'T: Multiple active aircraft
public class AircraftOrchestrator
{
	private IAircraftModule? _aircraft737;  // ❌
	private IAircraftModule? _aircraft777;  // ❌
	// Both active at once? NO!
}
```

---

## 🚀 Benefits

### For Client Developers
- ✅ **Simple**: One connection, one set of events
- ✅ **Reliable**: No reconnection on aircraft switch
- ✅ **Consistent**: Same API for all aircraft
- ✅ **Future-proof**: New aircraft work automatically

### For Server Implementation
- ✅ **Clear state**: One active module to track
- ✅ **Easy debugging**: Single aircraft state
- ✅ **Resource efficient**: No duplicate connections
- ✅ **No conflicts**: Can't have multiple aircraft fighting

### For End Users
- ✅ **Natural**: Users fly one plane at a time
- ✅ **Automatic**: Switch planes, bridge adapts
- ✅ **Transparent**: Client apps keep working
- ✅ **Zero config**: Server detects automatically

---

## 📊 Message Flow Summary

```
1. Client connects (generic)
   └─> Server: "Connected, no aircraft yet"

2. Aircraft becomes available (737)
   └─> Server: "AircraftConnected(Pmdg737)"
   └─> Client: "OK, now receiving 737 data"

3. User switches to 777
   └─> Server: "AircraftDisconnected(Pmdg737)"
   └─> Server: "AircraftConnected(Pmdg777)"
   └─> Client: "OK, now receiving 777 data"

✅ Same WebSocket connection throughout!
```

---

## 🛠️ Implementation Checklist

### Phase 2 (Next)
When implementing WebSocket server:
- [ ] Create `AircraftOrchestrator` with single `_activeAircraft` field
- [ ] Implement `DetectAndConnectAsync()` - first to connect wins
- [ ] Implement `SwitchAircraftAsync()` - clean disconnect, then reconnect
- [ ] Broadcast `AircraftConnected` message to all clients
- [ ] Broadcast `AircraftDisconnected` message to all clients
- [ ] Route commands to active aircraft module only

### Phase 3-4 (Aircraft Integration)
When integrating PMDG SDKs:
- [ ] `TryConnectAsync()` returns false if aircraft not found
- [ ] Clean disconnection on aircraft change
- [ ] Data callbacks only when module is active
- [ ] Test aircraft switching (737 → 777)

### Phase 7 (SDK)
When building client SDK:
- [ ] `ConnectAsync(string url)` - generic, no aircraft parameter
- [ ] `CurrentAircraft` property - updated by server messages
- [ ] `AircraftConnected` event - fired when aircraft becomes active
- [ ] `AircraftDisconnected` event - fired when aircraft disconnects
- [ ] `AircraftDataReceived` generic event - handles all aircraft
- [ ] Optional typed events (`Pmdg737DataReceived`, etc.) for convenience
- [ ] Example apps showing generic connection pattern

---

## 📚 Documentation Files

All architecture documentation is now complete and consistent:

```
FlightBridge/
├── .github/
│   └── copilot-instructions.md              ← Main architecture (updated)
├── docs/
│   ├── SINGLE_AIRCRAFT_PATTERN.md           ← Comprehensive guide
│   ├── CONNECTION_PATTERN_VISUAL.md         ← Visual diagrams
│   └── ARCHITECTURE_UPDATE_SINGLE_AIRCRAFT.md  ← Change summary
└── PHASE1_COMPLETE.md                       ← Phase 1 status
```

---

## 🎯 Summary

The single-aircraft, generic-client pattern is now clearly defined:

1. **Server**: Manages ONE active aircraft at a time
2. **Client**: Connects generically to one endpoint
3. **Protocol**: Generic envelope with aircraft type field
4. **Experience**: Seamless aircraft switching

This architecture will guide all future development of FlightBridge, ensuring a simple, reliable, and consistent experience for both developers and end users.

---

**Status**: ✅ Architecture Clarified and Documented  
**Ready For**: Phase 2 Implementation (WebSocket Server)
