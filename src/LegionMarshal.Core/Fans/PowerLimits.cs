using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;

namespace LegionMarshal.Core.Fans;

/// <summary>The power limits the 16IAX10 firmware lets us change (F5). Fixed ones (step 0) are never offered.</summary>
public enum PowerLimit
{
    Pl1,
    Pl2,
    CrossLoad,
    CpuTempLimit,
    GpuTempLimit,
    GpuTppOffset,
}

/// <summary>Range and per-mode firmware defaults of one adjustable limit, from LENOVO_CAPABILITY_DATA_01.</summary>
public sealed record PowerLimitRange(PowerLimit Id, int Min, int Max, int Step, IReadOnlyDictionary<PerformanceMode, int> Defaults)
{
    public string Name => PowerLimits.DisplayName(Id);
    public string Unit => PowerLimits.Unit(Id);

    public int DefaultFor(PerformanceMode mode) =>
        Defaults.TryGetValue(mode, out var v) ? v : Defaults.GetValueOrDefault(PerformanceMode.Custom, Min);

    /// <summary>Clamps to the range and snaps to the step.</summary>
    public int Clamp(int value)
    {
        value = Math.Clamp(value, Min, Max);
        if (Step > 1) value = Min + (value - Min) / Step * Step;
        return value;
    }
}

/// <summary>One row of LENOVO_CAPABILITY_DATA_01 as the parser needs it.</summary>
public readonly record struct CapabilityRow(uint Id, int Default, int Min, int Max, int Step);

public static class PowerLimits
{
    private const uint IdMask = 0xFFFF00FF;

    public static CapabilityID ToCapability(PowerLimit id) => id switch
    {
        PowerLimit.Pl1 => CapabilityID.CPULongTermPowerLimit,
        PowerLimit.Pl2 => CapabilityID.CPUShortTermPowerLimit,
        PowerLimit.CrossLoad => CapabilityID.CPUCrossLoadingPowerLimit,
        PowerLimit.CpuTempLimit => CapabilityID.CPUTemperatureLimit,
        PowerLimit.GpuTempLimit => CapabilityID.GPUTemperatureLimit,
        PowerLimit.GpuTppOffset => CapabilityID.GPUTotalProcessingPowerTargetOnAcOffsetFromBaseline,
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, null),
    };

    /// <summary>The id GetFeatureValue/SetFeatureValue take: mode byte cleared, like LLT's God Mode controllers.</summary>
    public static uint RawId(PowerLimit id) => (uint)ToCapability(id) & IdMask;

    public static string DisplayName(PowerLimit id) => id switch
    {
        PowerLimit.Pl1 => "CPU Sustained (PL1)",
        PowerLimit.Pl2 => "CPU Boost (PL2)",
        PowerLimit.CrossLoad => "CPU when GPU busy",
        PowerLimit.CpuTempLimit => "CPU Temp Limit",
        PowerLimit.GpuTempLimit => "GPU Temp Limit",
        PowerLimit.GpuTppOffset => "GPU Total Power",
        _ => id.ToString(),
    };

    public static string Unit(PowerLimit id) => id is PowerLimit.CpuTempLimit or PowerLimit.GpuTempLimit ? "°C" : "W";

    /// <summary>Config key, e.g. "pl1" (per profile: "pl1_turbo").</summary>
    public static string Key(PowerLimit id) => id.ToString().ToLowerInvariant();

    public static PerformanceMode? ModeFromByte(uint modeByte) => modeByte switch
    {
        0x01 => PerformanceMode.Silent,
        0x02 => PerformanceMode.Balanced,
        0x03 => PerformanceMode.Turbo,
        0xE0 => PerformanceMode.Extreme,
        0xFF => PerformanceMode.Custom,
        _ => null,
    };

    /// <summary>
    /// Builds the adjustable limits from capability rows. Range and step come from the Custom (0xFF) row, the
    /// default for each profile from that mode's row. Limits whose Custom row has step 0 are fixed and left out.
    /// </summary>
    public static IReadOnlyList<PowerLimitRange> Parse(IEnumerable<CapabilityRow> rows)
    {
        var list = rows.ToList();
        var result = new List<PowerLimitRange>();

        foreach (var id in Enum.GetValues<PowerLimit>())
        {
            var raw = RawId(id);
            var mine = list.Where(r => (r.Id & IdMask) == raw).ToList();
            var custom = mine.FirstOrDefault(r => ((r.Id >> 8) & 0xFF) == 0xFF);
            if (mine.Count == 0 || custom.Step <= 0 || custom.Max <= custom.Min) continue;

            var defaults = new Dictionary<PerformanceMode, int>();
            foreach (var r in mine)
                if (ModeFromByte((r.Id >> 8) & 0xFF) is { } mode)
                    defaults.TryAdd(mode, Math.Clamp(r.Default, custom.Min, custom.Max));

            result.Add(new PowerLimitRange(id, custom.Min, custom.Max, custom.Step, defaults));
        }

        return result;
    }
}
