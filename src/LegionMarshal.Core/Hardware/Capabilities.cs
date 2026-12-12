namespace LegionMarshal.Core.Hardware;

/// <summary>Everything the UI can show or hide. Unsupported capabilities are hidden, never greyed out.</summary>
public enum Capability
{
    PowerMode,
    CustomMode,
    ExtremeMode,
    GpuMode,
    RefreshRate,
    OverDrive,
    BatteryMode,
    FnLock,
    WinKeyLock,
    TouchpadLock,
    AlwaysOnUsb,
    InstantBoot,
    FlipToStart,
    WhiteKeyboardBacklight,
    OneLevelWhiteKeyboardBacklight,
    RgbKeyboard,
    SpectrumKeyboard,
    Sensors,
    NvidiaGpu,
    PawnIO,
}

/// <summary>Our own copy of the machine facts the UI needs, so the UI never touches LLT types.</summary>
public sealed record DeviceInfo(
    string Vendor,
    string MachineType,
    string Model,
    string Bios,
    int Generation,
    string Series,
    string SupportedPowerModes,
    int SmartFanVersion,
    int LegionZoneVersion,
    int GodModeVersion)
{
    public static readonly DeviceInfo Unknown = new("Unknown", "?", "Unknown device", "?", 0, "Unknown", "", 0, 0, 0);

    public string DisplayName => string.IsNullOrWhiteSpace(Model) ? MachineType : Model;
}

public sealed class CapabilitySnapshot
{
    public required bool IsLenovoGamingDevice { get; init; }
    public required DeviceInfo Device { get; init; }
    public required IReadOnlyDictionary<Capability, bool> Supported { get; init; }
    public required IReadOnlyDictionary<Capability, string> Errors { get; init; }

    public bool Has(Capability capability) => Supported.TryGetValue(capability, out var v) && v;

    public bool HasAny(params Capability[] capabilities) => capabilities.Any(Has);

    public static readonly CapabilitySnapshot Empty = new()
    {
        IsLenovoGamingDevice = false,
        Device = DeviceInfo.Unknown,
        Supported = new Dictionary<Capability, bool>(),
        Errors = new Dictionary<Capability, string>(),
    };
}
