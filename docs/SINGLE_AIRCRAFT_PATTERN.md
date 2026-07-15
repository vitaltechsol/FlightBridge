# FlightBridge: Single Aircraft & Generic Client Pattern

## Core Concept

**FlightBridge connects to ONE aircraft at a time.** Clients connect **generically** and are notified which aircraft is active.

---

## Architecture Overview

```
┌─────────────────────────────────────────────────────────┐
│                   FlightBridge Server                    │
│                                                          │
│  ┌────────────────────────────────────────────────┐    │
│  │      Aircraft Orchestrator (Core)              │    │
│  │                                                 │    │
│  │   ┌──────────────────────────────────────┐    │    │
│  │   │  Active Aircraft: PMDG 737           │    │    │
│  │   │  (or PMDG 777, or null if none)      │    │    │
│  │   └──────────────────────────────────────┘    │    │
│  │                                                 │    │
│  │   Available Modules:                           │    │
│  │   [✓] Pmdg737Module                           │    │
│  │   [✓] Pmdg777Module                           │    │
│  └────────────────────────────────────────────────┘    │
│                         │                                │
│                         │ Generic Protocol               │
│                         ▼                                │
│  ┌────────────────────────────────────────────────┐    │
│  │        WebSocket Server (Port 9000)            │    │
│  │    ws://localhost:9000/flightbridge            │    │
│  └────────────────────────────────────────────────┘    │
└─────────────────────────────────────────────────────────┘
						  │
		  ┌───────────────┼───────────────┐
		  │               │               │
	┌─────▼─────┐   ┌────▼────┐   ┌─────▼─────┐
	│  C# App   │   │ Python  │   │JavaScript │
	│  (SDK)    │   │  Client │   │   Web     │
	└───────────┘   └─────────┘   └───────────┘
		 Generic connection - same for all clients
```

---

## 1. Server Side: Single Aircraft Connection

### Aircraft Orchestrator (FlightBridge.Core)

```csharp
public class AircraftOrchestrator
{
	private IAircraftModule? _activeAircraft;
	private readonly List<IAircraftModule> _availableModules;
	private readonly ILogger _logger;

	public AircraftType? CurrentAircraftType => _activeAircraft?.AircraftType;
	public bool IsAircraftConnected => _activeAircraft != null;

	// Detect and connect to first available aircraft
	public async Task<bool> DetectAndConnectAsync()
	{
		_logger.Information("Scanning for aircraft...");

		foreach (var module in _availableModules)
		{
			try
			{
				if (await module.TryConnectAsync())
				{
					_activeAircraft = module;
					await _activeAircraft.StartAsync();

					_logger.Information("Connected to {Aircraft}", module.AircraftName);

					// Notify all WebSocket clients
					await BroadcastAircraftConnectedAsync(module.AircraftType);

					return true;
				}
			}
			catch (Exception ex)
			{
				_logger.Warning(ex, "Failed to connect to {Aircraft}", module.AircraftName);
			}
		}

		_logger.Information("No aircraft found");
		return false;
	}

	// Handle aircraft switch (e.g., user loads different plane in sim)
	public async Task HandleAircraftSwitchAsync()
	{
		if (_activeAircraft != null)
		{
			_logger.Information("Disconnecting from {Aircraft}", _activeAircraft.AircraftName);

			await _activeAircraft.StopAsync();
			await _activeAircraft.DisposeAsync();

			// Notify clients aircraft disconnected
			await BroadcastAircraftDisconnectedAsync(_activeAircraft.AircraftType);

			_activeAircraft = null;
		}

		// Try to find new aircraft
		await DetectAndConnectAsync();
	}
}
```

### Key Points:
- ✅ Only **one** `_activeAircraft` at any time
- ✅ First module to successfully connect wins
- ✅ Clean disconnection before switching
- ✅ Clients notified of connect/disconnect events

---

## 2. Client Side: Generic Connection Pattern

### The Client Doesn't Care Which Aircraft

Clients connect to FlightBridge **without knowing or caring** which aircraft is active:

```csharp
// ✅ CORRECT: Generic connection
var client = new FlightBridgeClient();
await client.ConnectAsync("ws://localhost:9000/flightbridge");

// Server tells client what's connected
client.AircraftConnected += (sender, e) => {
	Console.WriteLine($"Now connected to: {e.AircraftType}");
	Console.WriteLine($"Aircraft name: {e.AircraftName}");
};

client.AircraftDisconnected += (sender, e) => {
	Console.WriteLine($"Disconnected from: {e.AircraftType}");
};

// ❌ WRONG: Don't do aircraft-specific connections
// await client.ConnectToPmdg737Async(); // NO!
```

### Same WebSocket Connection, Different Aircraft

```csharp
var client = new FlightBridgeClient();
await client.ConnectAsync("ws://localhost:9000");

// Event 1: User is flying PMDG 737
// → Server sends AircraftConnected { AircraftType = Pmdg737 }
client.AircraftConnected += (sender, e) => {
	if (e.AircraftType == AircraftType.Pmdg737)
		Console.WriteLine("737 is active!");
};

// Client receives 737 data
client.AircraftDataReceived += (sender, e) => {
	if (e.Aircraft == AircraftType.Pmdg737)
	{
		// Handle 737-specific payload
		var data737 = MessagePackSerializer.Deserialize<Pmdg737Data>(e.Payload);
	}
};

// Event 2: User switches to PMDG 777 in sim
// → Server sends AircraftDisconnected { AircraftType = Pmdg737 }
// → Server sends AircraftConnected { AircraftType = Pmdg777 }
// → Client stays connected, just receives different data type

// Client receives 777 data now
client.AircraftDataReceived += (sender, e) => {
	if (e.Aircraft == AircraftType.Pmdg777)
	{
		// Handle 777-specific payload
		var data777 = MessagePackSerializer.Deserialize<Pmdg777Data>(e.Payload);
	}
};
```

---

## 3. Message Flow Examples

### Scenario 1: Connect to Server (No Aircraft Yet)

```
Client                          FlightBridge                    Aircraft
  │                                   │                             │
  ├─── WebSocket Connect ────────────>│                             │
  │                                   │                             │
  │<──── Connected (200 OK) ──────────┤                             │
  │                                   │                             │
  │<──── GetStatus Response ──────────┤                             │
  │      { Aircraft: Unknown }        │                             │
  │                                   │                             │
```

### Scenario 2: Aircraft Detected While Client Connected

```
Client                          FlightBridge                  SimConnect
  │                                   │                             │
  │       (already connected)         │                             │
  │                                   │<──── PMDG 737 Found ────────┤
  │                                   │                             │
  │                                   ├─ Start Pmdg737Module ───────>│
  │                                   │                             │
  │<──── AircraftConnected ───────────┤                             │
  │      { Aircraft: Pmdg737 }        │                             │
  │                                   │                             │
  │<──── AircraftData ────────────────┤<──── Data Stream ───────────┤
  │<──── AircraftData ────────────────┤<──── Data Stream ───────────┤
  │<──── AircraftData ────────────────┤<──── Data Stream ───────────┤
```

### Scenario 3: Client Sends Command

```
Client                          FlightBridge                  SimConnect
  │                                   │                             │
  ├─── SendEvent ────────────────────>│                             │
  │    { Aircraft: Pmdg737,           │                             │
  │      EventId: 0x12345,            │                             │
  │      Parameter: 100 }             │                             │
  │                                   │                             │
  │                                   ├─ Route to 737 Module ───────>│
  │                                   │                             │
  │<──── Success/Error ───────────────┤                             │
```

### Scenario 4: Aircraft Switch (737 → 777)

```
Client                          FlightBridge                  SimConnect
  │                                   │                             │
  │<──── AircraftData (737) ──────────┤<──── 737 Data ──────────────┤
  │                                   │                             │
  │               User loads PMDG 777 in simulator                  │
  │                                   │                             │
  │                                   │<──── 737 Disconnected ──────┤
  │<──── AircraftDisconnected ────────┤                             │
  │      { Aircraft: Pmdg737 }        │                             │
  │                                   │                             │
  │                                   │<──── 777 Detected ──────────┤
  │<──── AircraftConnected ───────────┤                             │
  │      { Aircraft: Pmdg777 }        │                             │
  │                                   │                             │
  │<──── AircraftData (777) ──────────┤<──── 777 Data ──────────────┤
  │                                   │                             │
  │    Same WebSocket connection! ✓   │                             │
```

---

## 4. SDK Design: Generic API

### FlightBridgeClient (C# SDK)

```csharp
public sealed class FlightBridgeClient : IAsyncDisposable
{
	// ✅ Generic connection - no aircraft specified
	public async Task ConnectAsync(string serverUrl)
	{
		await _webSocket.ConnectAsync(new Uri(serverUrl), CancellationToken.None);
	}

	// ✅ Generic disconnect
	public async Task DisconnectAsync()
	{
		await _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client disconnect", CancellationToken.None);
	}

	// ✅ Generic events - work for any aircraft
	public event EventHandler<AircraftConnectedEventArgs>? AircraftConnected;
	public event EventHandler<AircraftDisconnectedEventArgs>? AircraftDisconnected;
	public event EventHandler<AircraftDataEventArgs>? AircraftDataReceived;

	// ✅ Optional: Typed events for convenience
	public event EventHandler<Pmdg737DataEventArgs>? Pmdg737DataReceived;
	public event EventHandler<Pmdg777DataEventArgs>? Pmdg777DataReceived;

	// ✅ Generic command sending (aircraft type in message)
	public async Task SendEventAsync(AircraftType aircraft, uint eventId, uint parameter)
	{
		var message = new FlightBridgeMessage
		{
			Aircraft = aircraft,
			MessageType = MessageType.SendEvent,
			Payload = MessagePackSerializer.Serialize(new EventCommand
			{
				EventId = eventId,
				Parameter = parameter
			})
		};
		await SendMessageAsync(message);
	}

	// Current aircraft info
	public AircraftType? CurrentAircraft { get; private set; }
	public bool IsAircraftConnected => CurrentAircraft.HasValue && CurrentAircraft != AircraftType.Unknown;
}
```

---

## 5. Why This Design?

### ✅ Benefits

1. **Simplicity for Clients**
   - One connection handles all aircraft types
   - No need to reconnect when aircraft changes
   - Same API regardless of which plane is active

2. **Consistency**
   - Connection, disconnection, heartbeat - always the same
   - Only payload format varies by aircraft
   - Reduces client-side complexity

3. **Real-World Usage**
   - Users typically fly one aircraft per session
   - Switching planes during flight is rare
   - Server handles detection/switching automatically

4. **Extensibility**
   - Add new aircraft without changing client code
   - Client receives `AircraftConnected` with new type
   - Payload handling is the only aircraft-specific logic

### ❌ What We Avoid

1. **Aircraft-Specific Connections**
   ```csharp
   // DON'T DO THIS:
   await client.ConnectTo737Async();  // Bad!
   await client.ConnectTo777Async();  // Bad!
   ```

2. **Multiple Simultaneous Connections**
   ```csharp
   // DON'T DO THIS:
   var client737 = new Pmdg737Client();  // Bad!
   var client777 = new Pmdg777Client();  // Bad!
   ```

3. **Client-Side Aircraft Detection**
   ```csharp
   // DON'T DO THIS:
   if (isPmdg737Running)
	   await client.ConnectAsync("ws://localhost:9000/pmdg737");  // Bad!
   ```

---

## 6. Implementation Checklist

### Server (FlightBridge.Core)

- [ ] `AircraftOrchestrator` with single `_activeAircraft` field
- [ ] Poll registered modules in order (737 first, then 777)
- [ ] Broadcast `AircraftConnected` when module connects
- [ ] Broadcast `AircraftDisconnected` before switching
- [ ] Route `SendEvent` commands to active aircraft module
- [ ] Handle SimConnect disconnection and auto-reconnect

### Protocol (FlightBridge.Common)

- [x] `AircraftType` enum (Unknown, Pmdg737, Pmdg777)
- [x] `MessageType` enum (includes AircraftConnected/Disconnected)
- [x] `FlightBridgeMessage` with `Aircraft` field
- [ ] `AircraftConnectedPayload` (aircraft name, capabilities)
- [ ] `AircraftDisconnectedPayload` (reason)

### Client (FlightBridge.SDK)

- [ ] Single `ConnectAsync(string url)` method
- [ ] `AircraftConnected` event handler
- [ ] `AircraftDisconnected` event handler
- [ ] `AircraftDataReceived` generic event
- [ ] Optional typed events (Pmdg737DataReceived, etc.)
- [ ] `CurrentAircraft` property updated by events
- [ ] `SendEventAsync(AircraftType, eventId, param)` method

---

## 7. Example Client Applications

### Example 1: Simple Monitor (Any Aircraft)

```csharp
var client = new FlightBridgeClient();
await client.ConnectAsync("ws://localhost:9000");

client.AircraftConnected += (s, e) => 
	Console.WriteLine($"✈️ {e.AircraftName} connected!");

client.AircraftDataReceived += (s, e) => 
	Console.WriteLine($"📊 Data from {e.Aircraft}: {e.Data.Length} bytes");

Console.WriteLine("Monitoring any aircraft. Press Enter to quit.");
Console.ReadLine();
```

### Example 2: Aircraft-Specific Logic

```csharp
var client = new FlightBridgeClient();
await client.ConnectAsync("ws://localhost:9000");

client.AircraftDataReceived += (s, e) =>
{
	switch (e.Aircraft)
	{
		case AircraftType.Pmdg737:
			var data737 = MessagePackSerializer.Deserialize<Pmdg737Data>(e.Payload);
			Console.WriteLine($"737 Altitude: {data737.Altitude} ft");
			break;

		case AircraftType.Pmdg777:
			var data777 = MessagePackSerializer.Deserialize<Pmdg777Data>(e.Payload);
			Console.WriteLine($"777 Altitude: {data777.Altitude} ft");
			break;
	}
};
```

### Example 3: Web Dashboard (JavaScript)

```javascript
const ws = new WebSocket('ws://localhost:9000/flightbridge');

ws.onmessage = (event) => {
	const message = msgpack.decode(event.data);

	switch (message.messageType) {
		case MessageType.AircraftConnected:
			document.getElementById('status').textContent = 
				`Connected: ${message.aircraft}`;
			break;

		case MessageType.AircraftData:
			// Display data regardless of aircraft type
			updateDashboard(message.payload);
			break;
	}
};
```

---

## Summary

🎯 **Key Takeaway**: FlightBridge is a **single-aircraft bridge** with a **generic client interface**.

- Server manages **one active aircraft** at a time
- Clients connect **generically** to `ws://localhost:9000/flightbridge`
- Server **notifies** clients which aircraft is active
- Same connection works for **all aircraft types**
- Only **payload parsing** is aircraft-specific

This design keeps client applications simple while allowing FlightBridge to support multiple aircraft types seamlessly.
