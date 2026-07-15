#include "Pmdg737Module.h"
#include <string>
#include <thread>
#include <atomic>
#include <cstring>

// Stub implementation for Phase 1 - will integrate real PMDG SDK later
class Pmdg737Connection {
private:
	DataCallback dataCallback_;
	ErrorCallback errorCallback_;
	std::atomic<bool> connected_;
	std::atomic<bool> running_;
	std::thread workerThread_;
	std::string lastError_;

	void WorkerThreadProc() {
		// Stub: This will eventually call SimConnect_CallDispatch in a loop
		while (running_) {
			if (connected_) {
				// Simulate data callback with test data
				uint8_t testData[16] = {0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08,
										0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10};
				if (dataCallback_) {
					dataCallback_(testData, sizeof(testData));
				}
			}
			std::this_thread::sleep_for(std::chrono::milliseconds(100));
		}
	}

public:
	Pmdg737Connection(DataCallback dataCallback, ErrorCallback errorCallback)
		: dataCallback_(dataCallback),
		  errorCallback_(errorCallback),
		  connected_(false),
		  running_(false) {
	}

	~Pmdg737Connection() {
		Stop();
	}

	bool Connect() {
		// Stub: Will attempt SimConnect connection here
		// For now, just return true to test P/Invoke
		lastError_ = "";
		connected_ = true;
		return true;
	}

	bool Start() {
		if (!connected_) {
			lastError_ = "Not connected to aircraft";
			return false;
		}

		if (running_) {
			return true; // Already running
		}

		running_ = true;
		workerThread_ = std::thread(&Pmdg737Connection::WorkerThreadProc, this);
		return true;
	}

	void Stop() {
		if (running_) {
			running_ = false;
			if (workerThread_.joinable()) {
				workerThread_.join();
			}
		}
	}

	bool SendEvent(uint32_t eventId, uint32_t parameter) {
		// Stub: Will send to SimConnect here
		if (!connected_) {
			lastError_ = "Not connected to aircraft";
			return false;
		}
		// Placeholder - just return success
		return true;
	}

	bool IsConnected() const {
		return connected_;
	}

	const char* GetLastError() const {
		return lastError_.c_str();
	}

	void Disconnect() {
		Stop();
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
