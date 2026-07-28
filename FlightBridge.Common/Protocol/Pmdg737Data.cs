using MessagePack;

namespace FlightBridge.Common.Protocol;

/// <summary>
/// Data Transfer Object for PMDG 737 NG3 aircraft data.
/// This is a subset of the full PMDG_NG3_Data structure containing the most commonly used fields.
/// </summary>
[MessagePackObject]
public sealed class Pmdg737Data
{
    // MCP (Mode Control Panel / Autopilot)
    [Key(0)] public ushort McpCourse1 { get; set; }
    [Key(1)] public ushort McpCourse2 { get; set; }
    [Key(2)] public float McpIASMach { get; set; }  // IAS if >= 10.0, Mach if < 10.0
    [Key(3)] public ushort McpHeading { get; set; }
    [Key(4)] public ushort McpAltitude { get; set; }
    [Key(5)] public short McpVertSpeed { get; set; }
    [Key(6)] public bool McpATArmSw { get; set; }

    // MCP Annunciators
    [Key(10)] public bool McpAnnunN1 { get; set; }
    [Key(11)] public bool McpAnnunSpeed { get; set; }
    [Key(12)] public bool McpAnnunVNav { get; set; }
    [Key(13)] public bool McpAnnunLvlChg { get; set; }
    [Key(14)] public bool McpAnnunHdgSel { get; set; }
    [Key(15)] public bool McpAnnunLNav { get; set; }
    [Key(16)] public bool McpAnnunVorLoc { get; set; }
    [Key(17)] public bool McpAnnunApp { get; set; }
    [Key(18)] public bool McpAnnunAltHold { get; set; }
    [Key(19)] public bool McpAnnunVS { get; set; }
    [Key(20)] public bool McpAnnunCmdA { get; set; }
    [Key(21)] public bool McpAnnunCmdB { get; set; }
    [Key(22)] public bool McpAnnunCwsA { get; set; }
    [Key(23)] public bool McpAnnunCwsB { get; set; }

    // Autoflight System
    [Key(30)] public bool AfsAutothrottleServosConnected { get; set; }
    [Key(31)] public bool AfsControlsPitch { get; set; }
    [Key(32)] public bool AfsControlsRoll { get; set; }

    // FMC (Flight Management Computer)
    [Key(40)] public byte FmcTakeoffFlaps { get; set; }
    [Key(41)] public byte FmcV1 { get; set; }
    [Key(42)] public byte FmcVR { get; set; }
    [Key(43)] public byte FmcV2 { get; set; }

    // Gear
    [Key(50)] public byte GearLever { get; set; }  // 0: UP, 1: OFF, 2: DOWN
    [Key(51)] public bool[] GearAnnunLocked { get; set; } = new bool[3];
    [Key(52)] public bool[] GearAnnunTransit { get; set; } = new bool[3];

    // Engines
    [Key(60)] public bool[] EngineStarterOn { get; set; } = new bool[2];
    [Key(61)] public bool[] EngineReversers { get; set; } = new bool[2];
    [Key(62)] public float[] EngineN1 { get; set; } = new float[2];
    [Key(63)] public float[] EngineN2 { get; set; } = new float[2];
    [Key(64)] public float[] EngineEGT { get; set; } = new float[2];
    [Key(65)] public float[] EngineFuelFlow { get; set; } = new float[2];

    // Flaps
    [Key(70)] public byte FlapsLever { get; set; }
    [Key(71)] public float FlapsPosition { get; set; }

    // Lights
    [Key(80)] public byte[] LandingLights { get; set; } = new byte[2];  // 0: OFF, 1: OFF, 2: ON
    [Key(81)] public bool StrobeLightsOn { get; set; }
    [Key(82)] public bool NavLightsOn { get; set; }
    [Key(83)] public bool BeaconOn { get; set; }
    [Key(84)] public bool TaxiLightOn { get; set; }

    // Pressurization
    [Key(90)] public float CabinAltitude { get; set; }
    [Key(91)] public float CabinVS { get; set; }
    [Key(92)] public float CabinDiffPressure { get; set; }

    // General Status
    [Key(100)] public bool OnGround { get; set; }
    [Key(101)] public float IndicatedAltitude { get; set; }
    [Key(102)] public float IndicatedAirspeed { get; set; }
    [Key(103)] public float GroundSpeed { get; set; }
    [Key(104)] public float TrueAirspeed { get; set; }
    [Key(105)] public float MagneticHeading { get; set; }
    [Key(106)] public float TrueHeading { get; set; }
    [Key(107)] public float VerticalSpeed { get; set; }
    [Key(108)] public float Pitch { get; set; }
    [Key(109)] public float Bank { get; set; }

    // Timestamp
    [Key(200)] public long TimestampUtc { get; set; }
}
