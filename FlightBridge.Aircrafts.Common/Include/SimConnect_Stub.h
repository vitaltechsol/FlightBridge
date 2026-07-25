#pragma once

// SimConnect SDK wrapper for FlightBridge
// 
// This header provides two modes:
// 1. SIMCONNECT_STUB_MODE defined: Uses stub implementations for development without simulator
// 2. SIMCONNECT_STUB_MODE not defined: Uses real SimConnect SDK from MSFS/P3D
//
// Usage in aircraft modules:
//   #define SIMCONNECT_STUB_MODE  // Optional: for stub mode
//   #include <SimConnect_Stub.h>

#ifdef SIMCONNECT_STUB_MODE

// ============================================================================
// STUB MODE: Development without real SimConnect SDK
// ============================================================================

#include <cstdint>
#include <Windows.h>

// SimConnect data definition IDs
enum SIMCONNECT_DATA_DEFINITION_ID {
	DATA_DEFINITION_PMDG_NGX = 0
};

// SimConnect request IDs
enum SIMCONNECT_REQUEST_ID {
	REQUEST_PMDG_NGX_DATA = 0
};

// SimConnect client event IDs
enum SIMCONNECT_CLIENT_EVENT_ID {
	EVENT_PMDG_CONTROL = 0
};

// SimConnect notification groups
enum SIMCONNECT_NOTIFICATION_GROUP_ID {
	GROUP_PMDG = 0
};

// SimConnect periods
enum SIMCONNECT_PERIOD {
	SIMCONNECT_PERIOD_NEVER = 0,
	SIMCONNECT_PERIOD_ONCE = 1,
	SIMCONNECT_PERIOD_VISUAL_FRAME = 2,
	SIMCONNECT_PERIOD_SIM_FRAME = 3,
	SIMCONNECT_PERIOD_SECOND = 4
};

// SimConnect data request flags
constexpr DWORD SIMCONNECT_CLIENT_DATA_REQUEST_FLAG_CHANGED = 0x00000001;
constexpr DWORD SIMCONNECT_CLIENT_DATA_REQUEST_FLAG_TAGGED = 0x00000002;

// SimConnect receive structure IDs
constexpr DWORD SIMCONNECT_RECV_ID_NULL = 0;
constexpr DWORD SIMCONNECT_RECV_ID_EXCEPTION = 1;
constexpr DWORD SIMCONNECT_RECV_ID_OPEN = 2;
constexpr DWORD SIMCONNECT_RECV_ID_QUIT = 3;
constexpr DWORD SIMCONNECT_RECV_ID_EVENT = 4;
constexpr DWORD SIMCONNECT_RECV_ID_SIMOBJECT_DATA = 6;
constexpr DWORD SIMCONNECT_RECV_ID_CLIENT_DATA = 7;

// SimConnect exception IDs
constexpr DWORD SIMCONNECT_EXCEPTION_NONE = 0;
constexpr DWORD SIMCONNECT_EXCEPTION_ERROR = 1;

// Base receive structure
#pragma pack(push, 1)
struct SIMCONNECT_RECV {
	DWORD dwSize;
	DWORD dwVersion;
	DWORD dwID;
};

struct SIMCONNECT_RECV_OPEN : public SIMCONNECT_RECV {
	char szApplicationName[256];
	DWORD dwApplicationVersionMajor;
	DWORD dwApplicationVersionMinor;
	DWORD dwApplicationBuildMajor;
	DWORD dwApplicationBuildMinor;
	DWORD dwSimConnectVersionMajor;
	DWORD dwSimConnectVersionMinor;
	DWORD dwSimConnectBuildMajor;
	DWORD dwSimConnectBuildMinor;
	DWORD dwReserved1;
	DWORD dwReserved2;
};

struct SIMCONNECT_RECV_EXCEPTION : public SIMCONNECT_RECV {
	DWORD dwException;
	DWORD dwSendID;
	DWORD dwIndex;
};

struct SIMCONNECT_RECV_QUIT : public SIMCONNECT_RECV {
};

struct SIMCONNECT_RECV_SIMOBJECT_DATA : public SIMCONNECT_RECV {
	DWORD dwRequestID;
	DWORD dwObjectID;
	DWORD dwDefineID;
	DWORD dwFlags;
	DWORD dwentrynumber;
	DWORD dwoutof;
	DWORD dwDefineCount;
	// Data follows
};

struct SIMCONNECT_RECV_CLIENT_DATA : public SIMCONNECT_RECV {
	DWORD dwRequestID;
	DWORD dwObjectID;
	DWORD dwDefineID;
	DWORD dwFlags;
	DWORD dwentrynumber;
	// Data follows
};
#pragma pack(pop)

// SimConnect dispatch procedure callback
typedef void (CALLBACK *DispatchProc)(SIMCONNECT_RECV* pData, DWORD cbData, void* pContext);

// Stub function implementations (return success without side effects)
inline HRESULT SimConnect_Open(HANDLE* phSimConnect, LPCSTR szName, HWND hWnd, DWORD UserEventWin32, HANDLE hEventHandle, DWORD ConfigIndex) {
	*phSimConnect = reinterpret_cast<HANDLE>(0x12345678);
	return S_OK;
}

inline HRESULT SimConnect_Close(HANDLE hSimConnect) {
	return S_OK;
}

inline HRESULT SimConnect_CallDispatch(HANDLE hSimConnect, DispatchProc pfcnDispatch, void* pContext) {
	return S_OK;
}

inline HRESULT SimConnect_AddToDataDefinition(HANDLE hSimConnect, SIMCONNECT_DATA_DEFINITION_ID DefineID, const char* DatumName, const char* UnitsName, DWORD DatumType, float fEpsilon, DWORD DatumID) {
	return S_OK;
}

inline HRESULT SimConnect_RequestDataOnSimObject(HANDLE hSimConnect, SIMCONNECT_REQUEST_ID RequestID, SIMCONNECT_DATA_DEFINITION_ID DefineID, DWORD ObjectID, SIMCONNECT_PERIOD Period, DWORD Flags, DWORD origin, DWORD interval, DWORD limit) {
	return S_OK;
}

inline HRESULT SimConnect_MapClientEventToSimEvent(HANDLE hSimConnect, SIMCONNECT_CLIENT_EVENT_ID EventID, const char* EventName) {
	return S_OK;
}

inline HRESULT SimConnect_AddClientEventToNotificationGroup(HANDLE hSimConnect, SIMCONNECT_NOTIFICATION_GROUP_ID GroupID, SIMCONNECT_CLIENT_EVENT_ID EventID, BOOL bMaskable) {
	return S_OK;
}

inline HRESULT SimConnect_SetNotificationGroupPriority(HANDLE hSimConnect, SIMCONNECT_NOTIFICATION_GROUP_ID GroupID, DWORD uPriority) {
	return S_OK;
}

inline HRESULT SimConnect_TransmitClientEvent(HANDLE hSimConnect, DWORD ObjectID, SIMCONNECT_CLIENT_EVENT_ID EventID, DWORD dwData, SIMCONNECT_NOTIFICATION_GROUP_ID GroupID, DWORD Flags) {
	return S_OK;
}

#else

// ============================================================================
// REAL SDK MODE: Use actual SimConnect from MSFS/P3D
// ============================================================================

#include <Windows.h>
#include "../SimConnect SDK/include/SimConnect.h"

#endif // SIMCONNECT_STUB_MODE
