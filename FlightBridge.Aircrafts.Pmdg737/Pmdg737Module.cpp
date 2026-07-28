#include "Pmdg737Module.h"
#include "SDK/PMDG_NG3_SDK.h"

// Use stub mode for development without real SimConnect SDK
// Comment out for real simulator testing:
// #define SIMCONNECT_STUB_MODE
#include <SimConnect_Stub.h>

#include <string>
#include <thread>
#include <atomic>
#include <mutex>
#include <cstring>
#include <memory>

// SimConnect request IDs
enum {
	REQUEST_PMDG_NGX_DATA = 0
};

// SimConnect integration for PMDG 737 NGX
class Pmdg737Connection {
private:
	DataCallback dataCallback_;
	ErrorCallback errorCallback_;
	std::atomic<bool> connected_;
	std::atomic<bool> running_;
	std::thread dispatchThread_;
	std::string lastError_;
	mutable std::mutex errorMutex_;

	HANDLE hSimConnect_;
	PMDG_NG3_Data currentData_;
	std::mutex dataMutex_;

	// SimConnect dispatch callback
	static void CALLBACK DispatchProc(SIMCONNECT_RECV* pData, DWORD cbData, void* pContext) {
		auto* connection = static_cast<Pmdg737Connection*>(pContext);
		if (!connection) return;

		switch (pData->dwID) {
		case SIMCONNECT_RECV_ID_OPEN:
		{
			auto* openData = static_cast<SIMCONNECT_RECV_OPEN*>(pData);
			connection->OnSimConnectOpen(openData);
			break;
		}
		case SIMCONNECT_RECV_ID_QUIT:
		{
			connection->OnSimConnectQuit();
			break;
		}
		case SIMCONNECT_RECV_ID_EXCEPTION:
		{
			auto* ex = static_cast<SIMCONNECT_RECV_EXCEPTION*>(pData);
			connection->OnSimConnectException(ex);
			break;
		}
		case SIMCONNECT_RECV_ID_CLIENT_DATA:
		{
			// PMDG 737 uses client data for communication
			auto* clientData = static_cast<SIMCONNECT_RECV_CLIENT_DATA*>(pData);
			connection->OnDataReceived(clientData);
			break;
		}
		}
	}

	void OnSimConnectOpen(SIMCONNECT_RECV_OPEN* data) {
		// SimConnect opened successfully
		SetLastError("");
	}

	void OnSimConnectQuit() {
		// Simulator closed
		SetLastError("Simulator quit");
		connected_ = false;
	}

	void OnSimConnectException(SIMCONNECT_RECV_EXCEPTION* ex) {
		SetLastError("SimConnect exception: " + std::to_string(ex->dwException));
	}

	void OnDataReceived(SIMCONNECT_RECV_CLIENT_DATA* clientData) {
		if (clientData->dwDefineID != PMDG_NG3_DATA_DEFINITION) {
			return;
		}

		// Extract PMDG_NG3_Data from client data message
		// The data follows the header structure
		auto* pmdgData = reinterpret_cast<PMDG_NG3_Data*>(&clientData[1]);

		{
			std::lock_guard<std::mutex> lock(dataMutex_);
			std::memcpy(&currentData_, pmdgData, sizeof(PMDG_NG3_Data));
		}

		// Notify C# via callback
		if (dataCallback_) {
			dataCallback_(reinterpret_cast<const uint8_t*>(pmdgData), sizeof(PMDG_NG3_Data));
		}
	}

	void DispatchLoop() {
		while (running_) {
			if (hSimConnect_ && connected_) {
				HRESULT hr = SimConnect_CallDispatch(hSimConnect_, DispatchProc, this);
				if (FAILED(hr)) {
					SetLastError("SimConnect_CallDispatch failed");
					// Continue anyway - transient errors are common
				}
			}
			std::this_thread::sleep_for(std::chrono::milliseconds(10));
		}
	}

	void SetLastError(const std::string& error) {
		std::lock_guard<std::mutex> lock(errorMutex_);
		lastError_ = error;
		if (!error.empty() && errorCallback_) {
			errorCallback_(error.c_str());
		}
	}

public:
	Pmdg737Connection(DataCallback dataCallback, ErrorCallback errorCallback)
		: dataCallback_(dataCallback),
		  errorCallback_(errorCallback),
		  connected_(false),
		  running_(false),
		  hSimConnect_(nullptr) {
		std::memset(&currentData_, 0, sizeof(currentData_));
	}

	~Pmdg737Connection() {
		Disconnect();
	}

	bool Connect() {
		if (connected_) {
			return true;
		}

		// Open SimConnect connection
		HRESULT hr = SimConnect_Open(&hSimConnect_, "FlightBridge PMDG 737", nullptr, 0, nullptr, 0);
		if (FAILED(hr)) {
			SetLastError("Failed to open SimConnect connection");
			return false;
		}

		// Map PMDG_NG3_Data client data area
		hr = SimConnect_MapClientDataNameToID(hSimConnect_, PMDG_NG3_DATA_NAME, PMDG_NG3_DATA_ID);
		if (FAILED(hr)) {
			SetLastError("Failed to map PMDG data name to ID");
			SimConnect_Close(hSimConnect_);
			hSimConnect_ = nullptr;
			return false;
		}

		hr = SimConnect_AddToClientDataDefinition(hSimConnect_, PMDG_NG3_DATA_DEFINITION, 0, sizeof(PMDG_NG3_Data), 0, 0);
		if (FAILED(hr)) {
			SetLastError("Failed to add PMDG data definition");
			SimConnect_Close(hSimConnect_);
			hSimConnect_ = nullptr;
			return false;
		}

		hr = SimConnect_RequestClientData(hSimConnect_, PMDG_NG3_DATA_ID, REQUEST_PMDG_NGX_DATA, PMDG_NG3_DATA_DEFINITION, 
											SIMCONNECT_CLIENT_DATA_PERIOD_ON_SET, SIMCONNECT_CLIENT_DATA_REQUEST_FLAG_CHANGED, 0, 0, 0);
		if (FAILED(hr)) {
			SetLastError("Failed to request PMDG data");
			SimConnect_Close(hSimConnect_);
			hSimConnect_ = nullptr;
			return false;
		}

		// Map PMDG_NG3_Control client data area for sending events
		hr = SimConnect_MapClientDataNameToID(hSimConnect_, PMDG_NG3_CONTROL_NAME, PMDG_NG3_CONTROL_ID);
		if (FAILED(hr)) {
			SetLastError("Failed to map PMDG control name to ID");
			// Continue anyway - data reception is more important than sending
		}

		hr = SimConnect_AddToClientDataDefinition(hSimConnect_, PMDG_NG3_CONTROL_DEFINITION, 0, sizeof(PMDG_NG3_Control), 0, 0);
		if (FAILED(hr)) {
			SetLastError("Failed to add PMDG control definition");
			// Continue anyway
		}

		SetLastError("");
		connected_ = true;
		return true;
	}

	bool Start() {
		if (!connected_) {
			SetLastError("Not connected to SimConnect");
			return false;
		}

		if (running_) {
			return true; // Already running
		}

		running_ = true;
		dispatchThread_ = std::thread(&Pmdg737Connection::DispatchLoop, this);
		return true;
	}

	void Stop() {
		if (running_) {
			running_ = false;
			if (dispatchThread_.joinable()) {
				dispatchThread_.join();
			}
		}
	}

	bool SendEvent(uint32_t eventId, uint32_t parameter) {
		if (!connected_ || !hSimConnect_) {
			SetLastError("Not connected to SimConnect");
			return false;
		}

		// Send control event to PMDG aircraft via ClientData
		PMDG_NG3_Control control;
		control.Event = eventId;
		control.Parameter = parameter;

		HRESULT hr = SimConnect_SetClientData(hSimConnect_, PMDG_NG3_CONTROL_ID, PMDG_NG3_CONTROL_DEFINITION,
												0, 0, sizeof(PMDG_NG3_Control), &control);
		if (FAILED(hr)) {
			SetLastError("Failed to send PMDG control event");
			return false;
		}
		return true;
	}

	bool IsConnected() const {
		return connected_;
	}

	const char* GetLastError() const {
		std::lock_guard<std::mutex> lock(errorMutex_);
		return lastError_.c_str();
	}

	void Disconnect() {
		Stop();

		if (hSimConnect_) {
			SimConnect_Close(hSimConnect_);
			hSimConnect_ = nullptr;
		}

		connected_ = false;
	}
};

// C API Implementation
extern "C" {
	PMDG737_API void* InitPmdg737(DataCallback dataCallback, ErrorCallback errorCallback) {
		try {
			auto* connection = new Pmdg737Connection(dataCallback, errorCallback);
			return connection;
		}
		catch (...) {
			return nullptr;
		}
	}

	PMDG737_API bool ConnectPmdg737(void* handle) {
		if (!handle) return false;
		auto* connection = static_cast<Pmdg737Connection*>(handle);
		return connection->Connect();
	}

	PMDG737_API bool StartPmdg737(void* handle) {
		if (!handle) return false;
		auto* connection = static_cast<Pmdg737Connection*>(handle);
		return connection->Start();
	}

	PMDG737_API void StopPmdg737(void* handle) {
		if (!handle) return;
		auto* connection = static_cast<Pmdg737Connection*>(handle);
		connection->Stop();
	}

	PMDG737_API bool SendEvent(void* handle, uint32_t eventId, uint32_t parameter) {
		if (!handle) return false;
		auto* connection = static_cast<Pmdg737Connection*>(handle);
		return connection->SendEvent(eventId, parameter);
	}

	PMDG737_API bool IsConnected(void* handle) {
		if (!handle) return false;
		auto* connection = static_cast<Pmdg737Connection*>(handle);
		return connection->IsConnected();
	}

	PMDG737_API const char* GetLastErrorMessage(void* handle) {
		if (!handle) return "Invalid handle";
		auto* connection = static_cast<Pmdg737Connection*>(handle);
		return connection->GetLastError();
	}

	PMDG737_API void DisposePmdg737(void* handle) {
		if (!handle) return;
		auto* connection = static_cast<Pmdg737Connection*>(handle);
		delete connection;
	}
}



