using LegionMarshal.Core.Config;
using LegionMarshal.Core.Services;

namespace LegionMarshal.Core.Tuning;

/// <summary>An inclusive MHz range (min &lt;= max).</summary>
public sealed record ClockRange(int Min, int Max)
{
    public static readonly ClockRange None = new(0, 0);

    public bool IsAdjustable => Max > Min;

    public int Clamp(int value) => Math.Clamp(value, Min, Max);

    public override string ToString() => $"{Min}..{Max} MHz";
}

/// <summary>Core / memory clock offsets and an optional core clock limit (0 = driver default).</summary>
public sealed record GpuClocks(int CoreMhz, int MemoryMhz, int MaxClockMhz)
{
    public static readonly GpuClocks Stock = new(0, 0, 0);

    public bool IsStock => CoreMhz == 0 && MemoryMhz == 0 && MaxClockMhz == 0;

    public bool SameOffsets(GpuClocks other) => CoreMhz == other.CoreMhz && MemoryMhz == other.MemoryMhz;

    public override string ToString() => $"core {CoreMhz:+0;-0;0} MHz, memory {MemoryMhz:+0;-0;0} MHz, max clock {(MaxClockMhz == 0 ? "default" : $"{MaxClockMhz} MHz")}";
}

/// <summary>What the GPU tab can offer on this GPU: P0 offset ranges from the driver (DeltaRange) within our caps.</summary>
public sealed record GpuTuningRanges(string GpuName, ClockRange Core, ClockRange Memory, ClockRange DriverCore, ClockRange DriverMemory, bool MaxClockSupported)
{
    public bool OffsetsSupported => Core.IsAdjustable || Memory.IsAdjustable;
}

public sealed record GpuProfile(PerformanceMode Mode, GpuClocks Clocks, bool Apply)
{
    public GpuClocks Target => Apply ? Clocks : GpuClocks.Stock;
}

/// <summary>
/// Pure GPU-tuning rules (unit-tested) and the per-mode config keys (G-Helper names with our mode suffix):
/// gpu_core_turbo, gpu_memory_turbo, gpu_clock_limit_turbo, gpu_apply_turbo. Caps are twice G-Helper's defaults, with its
/// config keys (min_gpu_core / max_gpu_core -500..+500, min_gpu_memory / max_gpu_memory -1000..+1000), always inside
/// the driver's DeltaRange.
/// </summary>
public static class GpuTuning
{
    public const int Step = 5;
    public const int MaxClockLimit = 3000;
    public const int DefaultMinClockLimit = 400;

    public static int MinClockLimit => AppConfig.Get("min_gpu_clock", DefaultMinClockLimit);

    public static ClockRange CoreCap => new(AppConfig.Get("min_gpu_core", -500), AppConfig.Get("max_gpu_core", 500));

    public static ClockRange MemoryCap => new(AppConfig.Get("min_gpu_memory", -1000), AppConfig.Get("max_gpu_memory", 1000));

    /// <summary>Driver range (kHz) intersected with our cap (MHz). Empty / non-editable driver range = not adjustable.</summary>
    public static ClockRange Effective(int driverMinKhz, int driverMaxKhz, bool editable, ClockRange cap)
    {
        if (!editable || driverMaxKhz <= driverMinKhz) return ClockRange.None;
        var min = Math.Max(driverMinKhz / 1000, cap.Min);
        var max = Math.Min(driverMaxKhz / 1000, cap.Max);
        if (min > 0) min = 0;  // 0 (stock) must always be reachable
        if (max < 0) max = 0;
        return max > min ? new ClockRange(RoundUp(min), RoundDown(max)) : ClockRange.None;
    }

    public static int RoundToStep(int value) => (int)Math.Round(value / (double)Step, MidpointRounding.AwayFromZero) * Step;

    private static int RoundUp(int v) => (int)Math.Ceiling(v / (double)Step) * Step;

    private static int RoundDown(int v) => (int)Math.Floor(v / (double)Step) * Step;

    /// <summary>Offset to store / write: rounded to 5 MHz and inside the range.</summary>
    public static int NormalizeOffset(int value, ClockRange range) => range.IsAdjustable ? range.Clamp(RoundToStep(value)) : 0;

    /// <summary>Clock limit: 0 or anything at/above 3000 MHz = driver default (0); otherwise 400..2995, 5 MHz steps.</summary>
    public static int NormalizeMaxClock(int value, int minLimit = DefaultMinClockLimit)
    {
        if (value <= 0 || value >= MaxClockLimit) return 0;
        return Math.Clamp(RoundToStep(value), minLimit, MaxClockLimit - Step);
    }

    public static GpuClocks Normalize(GpuClocks clocks, GpuTuningRanges? ranges) => new(
        ranges is null ? RoundToStep(clocks.CoreMhz) : NormalizeOffset(clocks.CoreMhz, ranges.Core),
        ranges is null ? RoundToStep(clocks.MemoryMhz) : NormalizeOffset(clocks.MemoryMhz, ranges.Memory),
        ranges is { MaxClockSupported: false } ? 0 : NormalizeMaxClock(clocks.MaxClockMhz, MinClockLimit));

    /// <summary>The read-back matches if the driver reports the offset within 1 MHz (kHz rounding).</summary>
    public static bool OffsetsMatch(GpuClocks expected, int coreMhz, int memoryMhz) =>
        Math.Abs(expected.CoreMhz - coreMhz) <= 1 && Math.Abs(expected.MemoryMhz - memoryMhz) <= 1;

    // ------------------------------------------------------------------------------------------ profiles

    public static GpuProfile Load(PerformanceMode mode)
    {
        var p = ModeMapping.Key(mode);
        var clocks = new GpuClocks(
            AppConfig.Get(AppConfig.ProfileKey("gpu_core", p), 0),
            AppConfig.Get(AppConfig.ProfileKey("gpu_memory", p), 0),
            NormalizeMaxClock(AppConfig.Get(AppConfig.ProfileKey("gpu_clock_limit", p), 0)));
        return new GpuProfile(mode, clocks, AppConfig.Is(AppConfig.ProfileKey("gpu_apply", p)));
    }

    public static void Save(PerformanceMode mode, GpuClocks clocks)
    {
        var p = ModeMapping.Key(mode);
        AppConfig.Set(AppConfig.ProfileKey("gpu_core", p), clocks.CoreMhz);
        AppConfig.Set(AppConfig.ProfileKey("gpu_memory", p), clocks.MemoryMhz);
        AppConfig.Set(AppConfig.ProfileKey("gpu_clock_limit", p), clocks.MaxClockMhz);
    }

    public static void SetApply(PerformanceMode mode, bool on) => AppConfig.Set(AppConfig.ProfileKey("gpu_apply", ModeMapping.Key(mode)), on);

    public static void Reset(PerformanceMode mode)
    {
        var p = ModeMapping.Key(mode);
        foreach (var key in new[] { "gpu_core", "gpu_memory", "gpu_clock_limit", "gpu_apply" })
            AppConfig.Remove(AppConfig.ProfileKey(key, p));
    }
}
