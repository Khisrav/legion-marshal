namespace LegionMarshal.Core.Services;

// Our own types for everything the UI shows. The UI never sees LLT enums.

/// <summary>G-Helper names. Lenovo: Silent = Quiet, Balanced = Balance, Turbo = Performance (D1), Custom = God Mode.</summary>
public enum PerformanceMode
{
    Silent,
    Balanced,
    Turbo,
    Extreme,
    Custom,
}

/// <summary>G-Helper names. Lenovo hybrid states: Eco = iGPU only, Standard = hybrid, Optimized = hybrid auto, Ultimate = dGPU direct (MUX).</summary>
public enum GpuMode
{
    Eco,
    Standard,
    Optimized,
    Ultimate,
}

/// <summary>Positions of the battery slider: 0 Conservation, 1 Normal, 2 Rapid Charge.</summary>
public enum BatteryChargeMode
{
    Conservation,
    Normal,
    Rapid,
}

public enum ModeChangeResult
{
    Ok,
    /// <summary>Lenovo firmware refuses Turbo / Extreme / Custom on battery unless allowed (config allow_all_modes_on_battery).</summary>
    NeedsAc,
    Unsupported,
    Failed,
}

public enum GpuChangeResult
{
    Ok,
    /// <summary>Switching to or from Ultimate changes the MUX: takes effect after a restart.</summary>
    RestartRequired,
    /// <summary>The firmware accepted the mode but the dGPU is busy; it switches when apps release it.</summary>
    DgpuInUse,
    Unsupported,
    Failed,
}

public sealed record GpuChangeOutcome(GpuChangeResult Result, string? Message = null);

/// <summary>Built-in panel state. <see cref="Overdrive"/> is null when the panel has no Overdrive.</summary>
public sealed record ScreenState(int CurrentHz, IReadOnlyList<int> AvailableHz, bool Auto, bool? Overdrive)
{
    public int MaxHz => AvailableHz.Count > 0 ? AvailableHz.Max() : CurrentHz;
    public int LowHz => AutoSwitchPolicy.LowRefresh(AvailableHz);
    public bool CanSwitchRate => AvailableHz.Count >= 2;
}

/// <summary>One sensor sample. Null = not available (not elevated, not supported, or dGPU off). PCH = chipset sensor, which also drives the CPU fan at low steps.</summary>
public sealed record SensorReading(
    int? CpuTempC,
    int? GpuTempC,
    int? CpuFanRpm,
    int? GpuFanRpm,
    int? MidFanRpm,
    BatteryStatus Battery,
    int? PchTempC = null)
{
    public static readonly SensorReading Empty = new(null, null, null, null, null, BatteryStatus.Unknown);
}

/// <summary><see cref="Watts"/> is positive while charging, negative while discharging, null if unknown.</summary>
public sealed record BatteryStatus(int? Percent, double? Watts, bool OnAc)
{
    public static readonly BatteryStatus Unknown = new(null, null, true);
}

public enum ToggleId
{
    FnLock,
    WinKeyLock,
    TouchpadLock,
    AlwaysOnUsb,
    InstantBoot,
    FlipToStart,
    WhiteBacklight,
    OneLevelWhiteBacklight,
}

/// <summary>A device toggle with its options (raw values + display labels) and the current option index (-1 = unknown).</summary>
public sealed record DeviceToggleState(ToggleId Id, IReadOnlyList<string> Values, IReadOnlyList<string> Labels, int Index)
{
    public bool IsOn => Index >= 0 && Values[Index] != "Off";
}

/// <summary>Config keys added in Phase 1 (all default to off/absent, so first launch writes nothing).</summary>
public static class ConfigKeys
{
    /// <summary>Phase 1's single switch for "last used" on both sources; read only until auto_mode_ac / _battery exist.</summary>
    public const string AutoModeSwitch = "auto_mode_switch";
    /// <summary>Mode remembered for AC, e.g. "turbo".</summary>
    public const string ModeAc = "mode_ac";
    /// <summary>Mode remembered for battery, e.g. "silent".</summary>
    public const string ModeBattery = "mode_battery";
    /// <summary>1 = let Turbo / Extreme / Custom run on battery (LLT blocks them by default).</summary>
    public const string AllowAllModesOnBattery = "allow_all_modes_on_battery";
    /// <summary>1 = screen Auto: a refresh rate per power source (auto_screen_ac / _battery, default max / 60 Hz).</summary>
    public const string ScreenAuto = "screen_auto";

    /// <summary>1 = hide the window when it loses focus (G-Helper behaviour). Default off: the window stays open.</summary>
    public const string AutoHide = "auto_hide";

    /// <summary>1 = keep the window (and Extra / Fans) above other windows.</summary>
    public const string Topmost = "topmost";

    /// <summary>Shortcut that opens the window, e.g. "Ctrl+Alt+L". Absent: Ctrl+Shift+F12.</summary>
    public const string OpenHotkey = "open_hotkey";

    /// <summary>Firmware code of the Fn key that opens the window. Absent: none set.</summary>
    public const string OpenKey = "open_key";
}
