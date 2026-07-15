namespace FlightBridge.Common.Enums;

/// <summary>
/// Identifies the aircraft type for protocol messages.
/// </summary>
public enum AircraftType
{
    /// <summary>
    /// Unknown or no aircraft connected.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// PMDG 737 aircraft family.
    /// </summary>
    Pmdg737 = 1,

    /// <summary>
    /// PMDG 777 aircraft family.
    /// </summary>
    Pmdg777 = 2
}
