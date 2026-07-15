using System.Runtime.InteropServices;

namespace FlightBridge.Core.Native;

/// <summary>
/// P/Invoke wrapper for the native PMDG 737 module DLL.
/// </summary>
internal static class Pmdg737Native
{
    private const string DllName = "FlightBridge.Aircrafts.Pmdg737.dll";

    /// <summary>
    /// Callback delegate for receiving data from the native module.
    /// </summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void DataCallback(IntPtr data, UIntPtr length);

    /// <summary>
    /// Callback delegate for receiving error messages from the native module.
    /// </summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate void ErrorCallback([MarshalAs(UnmanagedType.LPStr)] string error);

    /// <summary>
    /// Initialize the PMDG 737 module and register callbacks.
    /// </summary>
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr InitPmdg737(
        [MarshalAs(UnmanagedType.FunctionPtr)] DataCallback dataCallback,
        [MarshalAs(UnmanagedType.FunctionPtr)] ErrorCallback errorCallback);

    /// <summary>
    /// Attempts to connect to the PMDG 737 via SimConnect.
    /// </summary>
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ConnectPmdg737(IntPtr handle);

    /// <summary>
    /// Starts data streaming from the PMDG 737.
    /// </summary>
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool StartPmdg737(IntPtr handle);

    /// <summary>
    /// Stops data streaming from the PMDG 737.
    /// </summary>
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void StopPmdg737(IntPtr handle);

    /// <summary>
    /// Sends an event to the PMDG 737 aircraft.
    /// </summary>
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SendEvent(IntPtr handle, uint eventId, uint parameter);

    /// <summary>
    /// Checks if the module is currently connected.
    /// </summary>
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsConnected(IntPtr handle);

    /// <summary>
    /// Gets the last error message.
    /// </summary>
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, EntryPoint = "GetLastErrorMessage")]
    [return: MarshalAs(UnmanagedType.LPStr)]
    public static extern string GetLastError(IntPtr handle);

    /// <summary>
    /// Disposes the PMDG 737 module and cleans up resources.
    /// </summary>
    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]
    public static extern void DisposePmdg737(IntPtr handle);
}
