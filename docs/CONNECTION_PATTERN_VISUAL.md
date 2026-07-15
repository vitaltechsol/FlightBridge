# FlightBridge Connection Pattern - Visual Guide

## ✅ CORRECT: Single Aircraft, Generic Client

```
					┌─────────────────────────────────────┐
					│      FlightBridge Server            │
					│                                     │
					│  ┌────────────────────────────┐    │
					│  │  Aircraft Orchestrator     │    │
					│  │                            │    │
					│  │  _activeAircraft:          │    │
					│  │    → Pmdg737Module  ✓      │    │
					│  │       (or null)            │    │
					│  │                            │    │
					│  │  Available:                │    │
					│  │    - Pmdg737Module         │    │
					│  │    - Pmdg777Module         │    │
					│  └────────────────────────────┘    │
					│             ↓                       │
					│  ┌────────────────────────────┐    │
					│  │    WebSocket Endpoint      │    │
					│  │ /flightbridge (generic)    │    │
					│  └────────────────────────────┘    │
					└──────────────┬──────────────────────┘
								   │
					Generic WebSocket Connection
								   │
		  ┌────────────────────────┼────────────────────────┐
		  │                        │                        │
	┌─────▼─────┐           ┌─────▼─────┐           ┌─────▼─────┐
	│ Client A  │           │ Client B  │           │ Client C  │
	│  (C#)     │           │  (Python) │           │   (Web)   │
	│           │           │           │           │           │
	│ Connected │           │ Connected │           │ Connected │
	│ to 737 ✓  │           │ to 737 ✓  │           │ to 737 ✓  │
	└───────────┘           └───────────┘           └───────────┘
		 Same data stream to all clients
```

**Key Points:**
- ✅ ONE active aircraft (737)
- ✅ ALL clients connect to same generic endpoint
- ✅ Server tells clients which aircraft is active
- ✅ Clients receive same data stream

---

## ❌ WRONG: Multiple Aircraft Connections

```
					┌─────────────────────────────────────┐
					│      FlightBridge Server            │
					│         ❌ DON'T DO THIS!           │
					│                                     │
					│  Pmdg737Module: ACTIVE ✗            │
					│  Pmdg777Module: ACTIVE ✗            │
					│    (both at same time!)             │
					│                                     │
					│  /flightbridge/737 ✗                │
					│  /flightbridge/777 ✗                │
					└──────────────┬──────────────────────┘
								   │
					❌ Aircraft-specific endpoints
								   │
		  ┌────────────────────────┼────────────────────────┐
		  │                        │                        │
	┌─────▼─────┐           ┌─────▼─────┐           ┌─────▼─────┐
	│ Client A  │           │ Client B  │           │ Client C  │
	│  (C#)     │           │  (Python) │           │   (Web)   │
	│           │           │           │           │           │
	│ 737 Only✗ │           │ 777 Only✗ │           │  Both? ✗  │
	└───────────┘           └───────────┘           └───────────┘
		 Clients tied to specific aircraft ❌
```

**Problems:**
- ❌ Multiple aircraft modules active simultaneously
- ❌ Aircraft-specific endpoints
- ❌ Clients must choose aircraft at connection time
- ❌ No automatic switching when user changes planes

---

## Aircraft Switching Flow

### Scenario: User switches from 737 to 777

```
Time: T0 - User flying PMDG 737
════════════════════════════════════════════════════════════

	Server                          Client
	┌──────────┐                   ┌──────────┐
	│ 737      │                   │          │
	│ ACTIVE   │ ─────[Data]─────→ │ Showing  │
	│          │ ─────[Data]─────→ │ 737 Data │
	│          │ ─────[Data]─────→ │          │
	└──────────┘                   └──────────┘
		 ↓

Time: T1 - User exits flight, loads 777
════════════════════════════════════════════════════════════

	Server                          Client
	┌──────────┐                   ┌──────────┐
	│ 737      │                   │          │
	│ STOPPING │ ──[Disconnect]──→ │ Aircraft │
	│          │                   │ Changed! │
	└──────────┘                   └──────────┘
		 ↓
	Scanning...
		 ↓

Time: T2 - 777 detected
════════════════════════════════════════════════════════════

	Server                          Client
	┌──────────┐                   ┌──────────┐
	│ 777      │                   │          │
	│ ACTIVE   │ ───[Connected]──→ │ Now 777! │
	│          │ ─────[Data]─────→ │ Showing  │
	│          │ ─────[Data]─────→ │ 777 Data │
	└──────────┘                   └──────────┘

✅ Same WebSocket connection throughout!
✅ Client automatically receives new aircraft data!
```

---

## Message Flow: Generic Connection

```
1. Client Connects (No Aircraft Yet)
═══════════════════════════════════════════════════════════

Client                           Server
  │                                 │
  ├────── Connect WS ──────────────→│
  │                                 │
  │←─────── 200 OK ─────────────────┤
  │                                 │
  │←── GetStatus: Aircraft=None ────┤
  │                                 │


2. Aircraft Becomes Available
═══════════════════════════════════════════════════════════

Client                           Server                  SimConnect
  │                                 │                         │
  │                                 │←── 737 Detected ────────┤
  │                                 │                         │
  │                                 ├─ Connect 737Module ─────→
  │                                 │                         │
  │←─ AircraftConnected(737) ───────┤                         │
  │                                 │                         │
  │←───── AircraftData ─────────────┤←─── 737 Data ───────────┤
  │←───── AircraftData ─────────────┤←─── 737 Data ───────────┤
  │                                 │                         │


3. Client Sends Command
═══════════════════════════════════════════════════════════

Client                           Server                  SimConnect
  │                                 │                         │
  ├─── SendEvent(737, id, param) ──→│                         │
  │                                 │                         │
  │                                 ├─ Route to 737Module ────→
  │                                 │                         │
  │←────── Success ─────────────────┤                         │
  │                                 │                         │


4. Aircraft Changes
═══════════════════════════════════════════════════════════

Client                           Server                  SimConnect
  │                                 │                         │
  │                                 │←── 737 Lost ────────────┤
  │                                 │                         │
  │←─ AircraftDisconnected(737) ────┤                         │
  │                                 │                         │
  │                                 │←── 777 Detected ─────────┤
  │                                 │                         │
  │←─ AircraftConnected(777) ───────┤                         │
  │                                 │                         │
  │←───── AircraftData ─────────────┤←─── 777 Data ───────────┤
  │                                 │                         │

  ✅ Client never disconnected WebSocket!
```

---

## Code Comparison

### ✅ CORRECT Implementation

```csharp
// SERVER SIDE
public class AircraftOrchestrator
{
	// Single aircraft field - the key to the pattern!
	private IAircraftModule? _activeAircraft;

	public async Task<bool> DetectAndConnectAsync()
	{
		foreach (var module in _modules)
		{
			if (await module.TryConnectAsync())
			{
				// Set THE one active aircraft
				_activeAircraft = module;

				// Tell all clients
				await BroadcastAircraftConnected(module.AircraftType);

				return true;
			}
		}
		return false;
	}
}

// CLIENT SIDE
public class FlightBridgeClient
{
	// Generic connection - no aircraft specified
	public async Task ConnectAsync(string url)
	{
		await _webSocket.ConnectAsync(new Uri(url));
	}

	// Generic event - handles ANY aircraft
	public event EventHandler<AircraftDataEventArgs> AircraftDataReceived;

	// Current aircraft is set by server
	public AircraftType? CurrentAircraft { get; private set; }
}

// USAGE
var client = new FlightBridgeClient();
await client.ConnectAsync("ws://localhost:9000/flightbridge");

client.AircraftDataReceived += (s, e) => 
{
	Console.WriteLine($"Data from {e.Aircraft}");
};
```

### ❌ WRONG Implementation

```csharp
// SERVER SIDE - DON'T DO THIS
public class AircraftOrchestrator
{
	// ❌ Multiple aircraft active at once
	private IAircraftModule? _aircraft737;
	private IAircraftModule? _aircraft777;

	public async Task ConnectAll()  // ❌ Bad!
	{
		_aircraft737 = await Connect737();
		_aircraft777 = await Connect777();
	}
}

// CLIENT SIDE - DON'T DO THIS
public class FlightBridgeClient
{
	// ❌ Aircraft-specific connections
	public async Task ConnectTo737Async(string url) { }
	public async Task ConnectTo777Async(string url) { }
}

// USAGE - DON'T DO THIS
var client = new FlightBridgeClient();
await client.ConnectTo737Async("ws://localhost:9000/737");  // ❌

client.Pmdg737DataReceived += (s, e) =>  // ❌ Tied to 737 only
{
	Console.WriteLine($"737 only!");
};
```

---

## Summary Diagram

```
┌────────────────────────────────────────────────────────────────┐
│                   FlightBridge Architecture                     │
│                                                                 │
│  Server Principle:  ONE aircraft at a time                     │
│  Client Principle:  ONE generic connection for all aircraft    │
│  Protocol:          Generic envelope + aircraft-specific data  │
│                                                                 │
│  ┌──────────────────────────────────────────────────────────┐ │
│  │                   Server (Core)                          │ │
│  │                                                          │ │
│  │   AircraftOrchestrator {                                │ │
│  │     _activeAircraft: IAircraftModule?  ← Single field  │ │
│  │   }                                                      │ │
│  │                                                          │ │
│  │   DetectAndConnect() {                                  │ │
│  │     foreach module:                                     │ │
│  │       if (module.TryConnect())                          │ │
│  │         _activeAircraft = module;  ← First wins        │ │
│  │         break;                                          │ │
│  │   }                                                      │ │
│  └──────────────────────────────────────────────────────────┘ │
│                           │                                     │
│                    Generic WebSocket                            │
│                  /flightbridge (no aircraft)                   │
│                           │                                     │
│  ┌──────────────────────────────────────────────────────────┐ │
│  │                   Clients (SDK)                          │ │
│  │                                                          │ │
│  │   ConnectAsync(url)            ← Generic connection     │ │
│  │   CurrentAircraft: AircraftType? ← Set by server       │ │
│  │   AircraftDataReceived         ← Handles any aircraft   │ │
│  └──────────────────────────────────────────────────────────┘ │
│                                                                 │
│  Result: Simple, reliable, future-proof ✅                     │
└────────────────────────────────────────────────────────────────┘
```

---

## Key Takeaways

1. 🎯 **Server manages ONE aircraft** - stored in single `_activeAircraft` field
2. 🔌 **Clients connect generically** - no aircraft type in connection URL
3. 📢 **Server notifies clients** - sends AircraftConnected/Disconnected messages
4. 🔄 **Same connection persists** - WebSocket stays open during aircraft switches
5. 🎁 **Only payload is aircraft-specific** - envelope is always generic

This pattern makes FlightBridge simple for client developers while maintaining flexibility for multiple aircraft types.
