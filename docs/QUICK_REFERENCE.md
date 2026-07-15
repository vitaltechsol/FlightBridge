# FlightBridge - Quick Reference Card

## 🎯 Core Principle

**ONE aircraft at a time. Generic client connections.**

---

## Server Side (C#)

### Aircraft Orchestrator
```csharp
public class AircraftOrchestrator
{
	private IAircraftModule? _activeAircraft;  // ← Single field!
}
```

### Detection
```csharp
// First to connect wins
foreach (var module in _modules)
{
	if (await module.TryConnectAsync())
	{
		_activeAircraft = module;
		await BroadcastAircraftConnected(module.AircraftType);
		break;  // Only one!
	}
}
```

---

## Client Side (C#)

### Connection
```csharp
var client = new FlightBridgeClient();
await client.ConnectAsync("ws://localhost:9000/flightbridge");
// ✅ Generic - no aircraft specified
```

### Events
```csharp
client.AircraftConnected += (s, e) => {
	Console.WriteLine($"Aircraft: {e.AircraftType}");
};

client.AircraftDataReceived += (s, e) => {
	// e.Aircraft tells you which type
};
```

### Commands
```csharp
await client.SendEventAsync(
	AircraftType.Pmdg737,  // ← Aircraft in message
	eventId, 
	parameter
);
```

---

## Protocol

### Message Envelope
```csharp
[MessagePackObject]
public sealed class FlightBridgeMessage
{
	[Key(0)] public int ProtocolVersion { get; set; }
	[Key(1)] public AircraftType Aircraft { get; set; }  // ← Here!
	[Key(2)] public MessageType MessageType { get; set; }
	[Key(3)] public long Sequence { get; set; }
	[Key(4)] public long TimestampUtc { get; set; }
	[Key(5)] public byte[]? Payload { get; set; }
}
```

### Message Types
```csharp
enum MessageType
{
	AircraftConnected = 0,     // Server → Client
	AircraftDisconnected = 1,  // Server → Client
	AircraftData = 2,          // Server → Client
	SendEvent = 100,           // Client → Server
}
```

---

## Client Flow

```
1. Connect (generic)
   client.ConnectAsync("ws://localhost:9000/flightbridge")

2. Wait for notification
   AircraftConnected → { Aircraft: Pmdg737 }

3. Receive data
   AircraftData → { Aircraft: Pmdg737, Payload: [...] }

4. Aircraft changes
   AircraftDisconnected → { Aircraft: Pmdg737 }
   AircraftConnected → { Aircraft: Pmdg777 }

✅ Same WebSocket connection!
```

---

## ✅ DO

```csharp
// Generic connection
await client.ConnectAsync("ws://localhost:9000/flightbridge");

// Generic events
client.AircraftDataReceived += (s, e) => {
	if (e.Aircraft == AircraftType.Pmdg737) { /* 737 */ }
	if (e.Aircraft == AircraftType.Pmdg777) { /* 777 */ }
};

// Aircraft in message
await client.SendEventAsync(AircraftType.Pmdg737, id, param);
```

---

## ❌ DON'T

```csharp
// ❌ Aircraft-specific connection
await client.ConnectTo737Async();

// ❌ Multiple clients
var client737 = new Pmdg737Client();
var client777 = new Pmdg777Client();

// ❌ Multiple active aircraft (server)
_activeAircraft737 = ...;
_activeAircraft777 = ...;
```

---

## Key Files

- `.github/copilot-instructions.md` - Full architecture
- `docs/SINGLE_AIRCRAFT_PATTERN.md` - Detailed guide
- `docs/CONNECTION_PATTERN_VISUAL.md` - Visual diagrams

---

**Remember**: One aircraft, one connection, generic API! 🚀
