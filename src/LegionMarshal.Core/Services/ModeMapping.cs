using System.Text;
using LenovoLegionToolkit.Lib;

namespace LegionMarshal.Core.Services;

/// <summary>Pure translations between our G-Helper-style types and LLT's Lenovo types. Unit-tested.</summary>
public static class ModeMapping
{
    // ---------------------------------------------------------------- performance modes

    public static PowerModeState ToLenovo(PerformanceMode mode) => mode switch
    {
        PerformanceMode.Silent => PowerModeState.Quiet,
        PerformanceMode.Balanced => PowerModeState.Balance,
        PerformanceMode.Turbo => PowerModeState.Performance,
        PerformanceMode.Extreme => PowerModeState.Extreme,
        PerformanceMode.Custom => PowerModeState.GodMode,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    public static PerformanceMode? FromLenovo(PowerModeState state) => state switch
    {
        PowerModeState.Quiet => PerformanceMode.Silent,
        PowerModeState.Balance => PerformanceMode.Balanced,
        PowerModeState.Performance => PerformanceMode.Turbo,
        PowerModeState.Extreme => PerformanceMode.Extreme,
        PowerModeState.GodMode => PerformanceMode.Custom,
        _ => null,
    };

    /// <summary>ThermalModeListener reports the firmware thermal mode (1, 2, 3, 224, 255).</summary>
    public static PerformanceMode? FromThermal(ThermalModeState state) => state switch
    {
        ThermalModeState.Quiet => PerformanceMode.Silent,
        ThermalModeState.Balance => PerformanceMode.Balanced,
        ThermalModeState.Performance => PerformanceMode.Turbo,
        ThermalModeState.Extreme => PerformanceMode.Extreme,
        ThermalModeState.GodMode => PerformanceMode.Custom,
        _ => null,
    };

    /// <summary>Config/profile key, e.g. "turbo" (used for per-profile keys like pl1_turbo and mode_ac).</summary>
    public static string Key(PerformanceMode mode) => mode.ToString().ToLowerInvariant();

    public static PerformanceMode? ParseKey(string? key) =>
        Enum.TryParse<PerformanceMode>(key, ignoreCase: true, out var mode) && Enum.IsDefined(mode) ? mode : null;

    public static string DisplayName(PerformanceMode mode) => mode.ToString();

    // ---------------------------------------------------------------- GPU modes

    public static HybridModeState ToLenovo(GpuMode mode) => mode switch
    {
        GpuMode.Eco => HybridModeState.OnIGPUOnly,
        GpuMode.Standard => HybridModeState.On,
        GpuMode.Optimized => HybridModeState.OnAuto,
        GpuMode.Ultimate => HybridModeState.Off,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    /// <summary>UMA (ThinkBook BIOS iGPU-only) has no G-Helper equivalent and is not offered.</summary>
    public static GpuMode? FromLenovo(HybridModeState state) => state switch
    {
        HybridModeState.OnIGPUOnly => GpuMode.Eco,
        HybridModeState.On => GpuMode.Standard,
        HybridModeState.OnAuto => GpuMode.Optimized,
        HybridModeState.Off => GpuMode.Ultimate,
        _ => null,
    };

    /// <summary>Ultimate flips the MUX (G-Sync / dGPU direct), which only takes effect after a restart.</summary>
    public static bool RequiresRestart(GpuMode from, GpuMode to) =>
        from != to && (from == GpuMode.Ultimate || to == GpuMode.Ultimate);

    public static string DisplayName(GpuMode mode) => mode.ToString();

    // ---------------------------------------------------------------- battery

    public static BatteryState ToLenovo(BatteryChargeMode mode) => mode switch
    {
        BatteryChargeMode.Conservation => BatteryState.Conservation,
        BatteryChargeMode.Normal => BatteryState.Normal,
        BatteryChargeMode.Rapid => BatteryState.RapidCharge,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null),
    };

    public static BatteryChargeMode FromLenovo(BatteryState state) => state switch
    {
        BatteryState.Conservation => BatteryChargeMode.Conservation,
        BatteryState.RapidCharge => BatteryChargeMode.Rapid,
        _ => BatteryChargeMode.Normal,
    };

    /// <summary>Slider position (0..2) to mode; out-of-range positions clamp.</summary>
    public static BatteryChargeMode FromSlider(int position) =>
        (BatteryChargeMode)Math.Clamp(position, (int)BatteryChargeMode.Conservation, (int)BatteryChargeMode.Rapid);

    public static int ToSlider(BatteryChargeMode mode) => (int)mode;

    public static string DisplayName(BatteryChargeMode mode) => mode switch
    {
        BatteryChargeMode.Conservation => "Conservation",
        BatteryChargeMode.Rapid => "Rapid Charge",
        _ => "Normal",
    };

    // ---------------------------------------------------------------- toggles

    /// <summary>Readable label for an LLT enum value name, e.g. "OnWhenSleeping" -> "On when sleeping".</summary>
    public static string ToggleLabel(string value) => value switch
    {
        "AcAdapter" => "AC adapter",
        "UsbPowerDelivery" => "USB-C PD",
        "AcAdapterAndUsbPowerDelivery" => "AC adapter + USB-C PD",
        _ => SplitWords(value),
    };

    public static string DisplayName(ToggleId id) => id switch
    {
        ToggleId.FnLock => "Fn Lock",
        ToggleId.WinKeyLock => "Disable Windows key",
        ToggleId.TouchpadLock => "Disable touchpad",
        ToggleId.AlwaysOnUsb => "Always-On USB",
        ToggleId.InstantBoot => "Instant Boot",
        ToggleId.FlipToStart => "Flip to Start (boot when the lid opens)",
        ToggleId.WhiteBacklight => "Keyboard backlight",
        ToggleId.OneLevelWhiteBacklight => "Keyboard backlight",
        _ => id.ToString(),
    };

    private static string SplitWords(string value)
    {
        if (string.IsNullOrEmpty(value)) return value;
        var sb = new StringBuilder(value.Length + 8);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(value[i - 1]))
            {
                sb.Append(' ');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }
}
