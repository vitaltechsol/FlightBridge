#pragma once

#include <cstdint>

// Export macro for DLL functions
#ifdef PMDG737MODULE_EXPORTS
#define PMDG737_API __declspec(dllexport)
#else
#define PMDG737_API __declspec(dllimport)
#endif

// C-style exports for P/Invoke
extern "C" {
	// Callback types for data and error notifications
	typedef void (*DataCallback)(const uint8_t* data, size_t length);
	typedef void (*ErrorCallback)(const char* error);

	/// <summary>
	/// Initialize the PMDG 737 module and register callbacks.
	/// Returns a handle to the module instance, or nullptr on failure.
	/// </summary>
	PMDG737_API void* InitPmdg737(DataCallback dataCallback, ErrorCallback errorCallback);

	/// <summary>
	/// Attempts to connect to the PMDG 737 via SimConnect.
	/// Returns true if connection successful, false otherwise.
	/// </summary>
	PMDG737_API bool ConnectPmdg737(void* handle);

	/// <summary>
	/// Starts data streaming from the PMDG 737.
	/// </summary>
	PMDG737_API bool StartPmdg737(void* handle);

	/// <summary>
	/// Stops data streaming from the PMDG 737.
	/// </summary>
	PMDG737_API void StopPmdg737(void* handle);

	/// <summary>
	/// Sends an event to the PMDG 737 aircraft.
	/// </summary>
	/// <param name="handle">Module handle</param>
	/// <param name="eventId">PMDG event ID</param>
	/// <param name="parameter">Event parameter value</param>
	PMDG737_API bool SendEvent(void* handle, uint32_t eventId, uint32_t parameter);

	/// <summary>
	/// Checks if the module is currently connected.
	/// </summary>
	PMDG737_API bool IsConnected(void* handle);

	/// <summary>
	/// Gets the last error message.
	/// </summary>
	PMDG737_API const char* GetLastErrorMessage(void* handle);

	/// <summary>
	/// Disposes the PMDG 737 module and cleans up resources.
	/// </summary>
	PMDG737_API void DisposePmdg737(void* handle);
}
