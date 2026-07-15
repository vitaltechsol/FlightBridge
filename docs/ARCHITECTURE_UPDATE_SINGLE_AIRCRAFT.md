# Architecture Update: Single Aircraft & Generic Client Clarification

**Date**: January 2025  
**Scope**: Architecture documentation update

## Changes Made

### 1. Updated `.github/copilot-instructions.md`

#### Added "Core Principles" Section
Explicitly states at the top of the document:
- ✅ FlightBridge connects to **ONE aircraft at a time**
- ✅ Clients connect in a **generic, aircraft-agnostic way**
- ✅ Server notifies clients which aircraft is active
- ✅ Same connection works for all aircraft types

#### Replaced "Aircraft Detection Strategy" with "Single Aircraft Connection Model"
- More comprehensive explanation of the one-aircraft-at-a-time pattern
- Added `AircraftOrchestrator` code example showing single `_activeAircraft` field
- Included complete client perspective examples
- Shows aircraft switching workflow

#### Updated SDK Design Section
- Renamed to emphasize "Generic, Aircraft-Agnostic Client" philosophy
- Added `CurrentAircraft` property to track active aircraft
- Clarified that connection methods don't specify aircraft type
- Comments emphasize that aircraft type is in messages, not method signatures

### 2. Created `docs/SINGLE_AIRCRAFT_PATTERN.md`

New comprehensive guide covering:

#### Architecture Overview
- Visual diagram showing single active aircraft
- Clear explanation of server-side orchestration

#### Server Implementation
- `AircraftOrchestrator` with single `_activeAircraft` field
- Detection logic (first to connect wins)
- Aircraft switch handling
- Client notification patterns

#### Client Implementation
- Generic connection examples (what to do ✅)
- Anti-patterns (what NOT to do ❌)
- Event handling for aircraft connect/disconnect
- Same WebSocket for different aircraft

#### Message Flow Diagrams
- Scenario 1: Connect with no aircraft
- Scenario 2: Aircraft detected while connected
- Scenario 3: Sending commands
- Scenario 4: Aircraft switch (737 → 777)

#### SDK Design Examples
- Generic API design
- Event-driven architecture
- Optional typed events for convenience

#### Benefits & Rationale
- Why single-aircraft design
- Why generic client interface
- Real-world usage patterns

#### Implementation Checklist
- Server tasks
- Protocol tasks
- Client SDK tasks

#### Example Applications
- Simple monitor (any aircraft)
- Aircraft-specific logic (switch statement)
- Web dashboard (JavaScript)

---

## Key Architectural Decisions Clarified

### ✅ DO: Generic Client Design

```csharp
// Connect generically
var client = new FlightBridgeClient();
await client.ConnectAsync("ws://localhost:9000/flightbridge");

// Server tells you what's active
client.AircraftConnected += (sender, e) => {
	Console.WriteLine($"Now flying: {e.AircraftType}");
};

// Same event for all aircraft
client.AircraftDataReceived += (sender, e) => {
	// e.Aircraft tells you which type
	// e.Payload contains aircraft-specific data
};
```

### ❌ DON'T: Aircraft-Specific Connections

```csharp
// WRONG - Don't do this!
await client.ConnectTo737Async();
await client.ConnectTo777Async();

// WRONG - Don't do this!
var client737 = new Pmdg737Client();
var client777 = new Pmdg777Client();
```

### ✅ DO: Single Active Aircraft (Server)

```csharp
public class AircraftOrchestrator
{
	private IAircraftModule? _activeAircraft;  // Only ONE!

	public async Task<bool> DetectAndConnectAsync()
	{
		foreach (var module in _availableModules)
		{
			if (await module.TryConnectAsync())
			{
				_activeAircraft = module;  // Set the one active aircraft
				return true;
			}
		}
		return false;
	}
}
```

### ❌ DON'T: Multiple Simultaneous Connections

```csharp
// WRONG - Don't do this!
public class AircraftOrchestrator
{
	private IAircraftModule? _aircraft737;
	private IAircraftModule? _aircraft777;
	// Both active at the same time? NO!
}
```

---

## Updated Protocol Guarantees

### Server Guarantees
1. **At most ONE aircraft connected** at any given time
2. **Clients notified** when aircraft connects (AircraftConnected message)
3. **Clients notified** when aircraft disconnects (AircraftDisconnected message)
4. **Automatic detection** and reconnection when aircraft changes
5. **WebSocket connection persists** through aircraft switches

### Client Expectations
1. Connect to **generic endpoint**: `ws://localhost:9000/flightbridge`
2. Wait for `AircraftConnected` message to know which aircraft
3. Handle `AircraftDisconnected` when aircraft changes
4. Parse `AircraftData` based on `Aircraft` field in message
5. Send commands with `AircraftType` specified in message payload

---

## Benefits of This Design

### For Client Developers
- ✅ **Simple**: One connection handles everything
- ✅ **Reliable**: No reconnection needed when aircraft changes
- ✅ **Consistent**: Same API regardless of aircraft type
- ✅ **Future-proof**: New aircraft types work automatically

### For Server Implementation
- ✅ **Clear responsibility**: One module active at a time
- ✅ **Easier to debug**: Single state to track
- ✅ **Resource efficient**: No duplicate connections
- ✅ **Fail-safe**: Can't have conflicting states

### For End Users
- ✅ **Natural workflow**: Users fly one plane at a time anyway
- ✅ **Automatic detection**: Switch planes, bridge adapts
- ✅ **Transparent**: Client apps keep working
- ✅ **No configuration**: Server figures it out

---

## Example: Aircraft Switch Workflow

User is flying PMDG 737, then loads PMDG 777:

```
1. User flying 737
   └─> FlightBridge connected to Pmdg737Module
	   └─> Clients receiving 737 data

2. User exits flight, loads 777
   └─> FlightBridge detects 737 disconnect
	   └─> Sends AircraftDisconnected(Pmdg737) to clients
	   └─> Stops Pmdg737Module

3. FlightBridge scans for aircraft
   └─> Finds 777, connects to Pmdg777Module
	   └─> Sends AircraftConnected(Pmdg777) to clients

4. User flying 777
   └─> FlightBridge connected to Pmdg777Module
	   └─> Clients receiving 777 data

✅ Client WebSocket never disconnected!
```

---

## Documentation Structure

```
FlightBridge/
├── .github/
│   └── copilot-instructions.md        ← Updated: Core Principles + Single Aircraft Model
├── docs/
│   └── SINGLE_AIRCRAFT_PATTERN.md     ← New: Comprehensive guide
└── PHASE1_COMPLETE.md                 ← Existing: Phase 1 summary
```

---

## Next Steps for Implementation

### Phase 2 (Current)
When implementing WebSocket server and aircraft orchestrator:
- [ ] Implement `AircraftOrchestrator` with single `_activeAircraft` field
- [ ] Add logic to broadcast `AircraftConnected` message
- [ ] Add logic to broadcast `AircraftDisconnected` message
- [ ] Ensure only one aircraft module can be active
- [ ] Test aircraft switching workflow

### Phase 3 (PMDG 737)
When integrating PMDG SDK:
- [ ] Ensure `TryConnectAsync` returns false if aircraft not found
- [ ] Proper cleanup on disconnect
- [ ] Data callbacks only when aircraft is active

### Phase 7 (SDK)
When building client SDK:
- [ ] `ConnectAsync` takes only URL (no aircraft parameter)
- [ ] `CurrentAircraft` property tracks active aircraft
- [ ] `AircraftConnected/Disconnected` events exposed
- [ ] Example applications demonstrate generic pattern

---

## Summary

🎯 **Core Message**: FlightBridge is a **single-aircraft bridge** with **generic client connections**.

- Server: ONE aircraft at a time
- Client: ONE connection for all aircraft
- Protocol: Generic envelope, aircraft-specific payload
- Experience: Seamless aircraft switching

This architecture is now clearly documented and will guide all future implementation work.
