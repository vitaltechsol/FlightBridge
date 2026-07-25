# Phase 3, Step 1: PMDG SDK Integration - Complete ✅

**Date**: 2025-01-13  
**Status**: ✅ Complete

---

## Overview

Successfully integrated the real PMDG 737 NG3 SDK into the native C++ module. The workspace now contains the official PMDG SDK headers and a SimConnect stub for development.

---

## What Was Accomplished

### 1. Real PMDG SDK Integration

- **Location**: `FlightBridge.Aircrafts.Pmdg737/SDK/PMDG_NG3_SDK.h`
- **Size**: 1,886 lines
- **Key Structures**:
  - `PMDG_NG3_Data` - Main aircraft data structure
  - `PMDG_NG3_Control` - Control event structure
  - `PMDG_NG3_CDU_Screen` - CDU display data

### 2. SimConnect Stub Wrapper

- **Location**: `FlightBridge.Aircrafts.Pmdg737/SimConnect_Stub.h`
- **Purpose**: Allows development without the actual SimConnect SDK installed
- **Features**:
  - Conditional compilation (`#ifdef SIMCONNECT_STUB_MODE`)
  - Stub implementations return `S_OK` for testing
  - Real SDK can be swapped in by removing the define

### 3. Native Module Updates

**File**: `FlightBridge.Aircrafts.Pmdg737/Pmdg737Module.cpp`

- Updated to use `PMDG_NG3_Data` structure
- Updated to handle `SIMCONNECT_RECV_CLIENT_DATA` (PMDG uses client data areas)
- Dispatch loop implemented with proper callback handling
- Thread-safe error handling with mutex

**Key Changes**:
```cpp
// Uses real PMDG SDK structures
#include "SDK/PMDG_NG3_SDK.h"

// Uses SimConnect stub for development
#define SIMCONNECT_STUB_MODE
#include "SimConnect_Stub.h"

// Updated data handling
PMDG_NG3_Data currentData_;

// Proper client data reception
void OnDataReceived(SIMCONNECT_RECV_CLIENT_DATA* clientData) {
	if (clientData->dwDefineID != PMDG_NG3_DATA_DEFINITION) return;
	auto* pmdgData = reinterpret_cast<PMDG_NG3_Data*>(&clientData[1]);
	// ... handle data
}
```

### 4. Build System Cleanup

- Removed PMDG SDK test files that required full SimConnect SDK
  - `SDK/PMDG_NG3_ConnectionTest.cpp`
  - `SDK/PMDG_NG3_SDK_CDU_Test.cpp`
- Updated `.vcxproj` to exclude test files
- Fixed Windows.h type conflicts in SimConnect stub

---

## PMDG SDK Key Constants

```cpp
#define PMDG_NG3_DATA_NAME           "PMDG_NG3_Data"
#define PMDG_NG3_DATA_ID             0x4E473331
#define PMDG_NG3_DATA_DEFINITION     0x4E473332
#define PMDG_NG3_CONTROL_NAME        "PMDG_NG3_Control"
#define PMDG_NG3_CONTROL_ID          0x4E473333
#define PMDG_NG3_CONTROL_DEFINITION  0x4E473334

#define THIRD_PARTY_EVENT_ID_MIN     0x00011000  // 69632
```

### Event ID Examples

```cpp
#define EVT_MCP_COURSE_SELECTOR_L    (THIRD_PARTY_EVENT_ID_MIN + 376)
#define EVT_MCP_ALTITUDE_SELECTOR    (THIRD_PARTY_EVENT_ID_MIN + 400)
#define EVT_MCP_HDG_SEL_SWITCH       (THIRD_PARTY_EVENT_ID_MIN + 392)
#define EVT_OH_ELEC_BATTERY_SWITCH   (THIRD_PARTY_EVENT_ID_MIN + 1)
```

---

## Data Flow Architecture

```
┌─────────────────────────────────────────────────────────────┐
│ MSFS / Prepar3D with PMDG 737                               │
│ (737NG3_Options.ini: EnableDataBroadcast=1)                 │
└──────────────────────┬──────────────────────────────────────┘
					   │ SimConnect Client Data Area
					   │ (PMDG_NG3_DATA_NAME)
					   ▼
┌─────────────────────────────────────────────────────────────┐
│ Pmdg737Module.dll (Native C++)                              │
│ ┌─────────────────────────────────────────────────────────┐ │
│ │ SimConnect Dispatch Loop (dedicated thread)             │ │
│ │ - SimConnect_CallDispatch() every 10ms                  │ │
│ │ - OnDataReceived(SIMCONNECT_RECV_CLIENT_DATA*)          │ │
│ │ - Extract PMDG_NG3_Data structure                       │ │
│ └─────────────────────────────────────────────────────────┘ │
│                            │                                 │
│                            ▼                                 │
│ ┌─────────────────────────────────────────────────────────┐ │
│ │ DataCallback(const uint8_t* data, size_t length)        │ │
│ │ - Marshal to C# via P/Invoke callback                   │ │
│ └─────────────────────────────────────────────────────────┘ │
└──────────────────────┬──────────────────────────────────────┘
					   │ P/Invoke callback
					   ▼
┌─────────────────────────────────────────────────────────────┐
│ FlightBridge.Core (C#)                                      │
│ - Pmdg737Module.cs receives byte[] data                     │
│ - Maps to Pmdg737Data C# model                              │
│ - Serializes to MessagePack                                 │
│ - Broadcasts via WebSocket to all clients                   │
└─────────────────────────────────────────────────────────────┘
```

---

## Control Event Flow

```
Client → WebSocket → FlightBridge.Core → Pmdg737Module.cs
											 ↓
									  P/Invoke: SendEvent(eventId, param)
											 ↓
									  Pmdg737Module.dll
											 ↓
									  PMDG_NG3_Control control;
									  control.Event = eventId;
									  control.Parameter = param;
											 ↓
									  SimConnect_SetClientData(PMDG_NG3_CONTROL_ID, ...)
											 ↓
									  PMDG 737 Aircraft in Simulator
```

---

## Next Steps (Step 2)

1. Implement full SimConnect connection logic:
   - `SimConnect_MapClientDataNameToID` for data and control areas
   - `SimConnect_AddToClientDataDefinition` for structure layout
   - `SimConnect_RequestClientData` with `SIMCONNECT_CLIENT_DATA_PERIOD_ON_SET`

2. Handle connection lifecycle:
   - Auto-reconnect on SimConnect quit
   - Detect PMDG aircraft presence
   - Handle data change notifications

3. Test with stub mode (no simulator required)

4. Document how to switch to real SimConnect SDK when available

---

## Build Status

✅ **All projects build successfully**

```
FlightBridge.Common              ✅
FlightBridge.Core                ✅
FlightBridge.SDK                 ✅
FlightBridge.Examples            ✅
FlightBridge.ServerHost          ✅
FlightBridge.Aircrafts.Pmdg737   ✅ (Native C++ DLL)
```

---

## Files Modified

### Created
- `FlightBridge.Aircrafts.Pmdg737/SDK/PMDG_NG3_SDK.h` (from PMDG)
- `FlightBridge.Aircrafts.Pmdg737/SimConnect_Stub.h`
- `docs/PHASE3_STEP1_SDK_INTEGRATION.md`

### Modified
- `FlightBridge.Aircrafts.Pmdg737/Pmdg737Module.cpp`
- `FlightBridge.Aircrafts.Pmdg737/FlightBridge.Aircrafts.Pmdg737.vcxproj`
- `.github/copilot-instructions.md` (Phase 3 roadmap updated)

### Removed
- `FlightBridge.Aircrafts.Pmdg737/PMDG_NGX_SDK.h` (temporary stub, replaced with real SDK)
- `FlightBridge.Aircrafts.Pmdg737/SDK/PMDG_NG3_ConnectionTest.cpp` (test file, not needed)
- `FlightBridge.Aircrafts.Pmdg737/SDK/PMDG_NG3_SDK_CDU_Test.cpp` (test file, not needed)

---

**Phase 3, Step 1: Complete ✅**  
Ready to proceed to Step 2: Implement SimConnect connection logic
