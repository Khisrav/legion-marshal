using LegionMarshal.Core.Config;
using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;

namespace LegionMarshal.Core.Fans;

/// <summary>Everything the Fans + Power window stores for one performance mode.</summary>
public sealed record FanProfile(
    PerformanceMode Mode,
    int[] Curve,
    bool ApplyFans,
    bool ApplyPower,
    IReadOnlyDictionary<PowerLimit, int> Limits,
    bool UseNativeMode)
{
    /// <summary>Anything to apply beyond the plain firmware mode.</summary>
    public bool IsCustomised => ApplyFans || ApplyPower;
}

/// <summary>What to do for a mode: which firmware mode to select and what to write on top of it.</summary>
public sealed record ApplyPlan(
    PerformanceMode Profile,
    PowerModeState FirmwareMode,
    int[]? FanTable,
    IReadOnlyDictionary<PowerLimit, int> Limits,
    bool Virtual)
{
    public bool HasExtras => FanTable is not null || Limits.Count > 0;
}

/// <summary>
/// Per-profile settings in config.json (G-Helper style flat keys with a profile suffix):
/// fan_curve_turbo "1,2,...", fan_apply_turbo, power_apply_turbo, pl1_turbo ..., native_turbo.
/// </summary>
public static class FanProfiles
{
    public static FanProfile Load(PerformanceMode mode, IReadOnlyList<PowerLimitRange> ranges, bool probeNativeOk)
    {
        var p = ModeMapping.Key(mode);
        var curve = FanCurve.Parse(AppConfig.GetString(AppConfig.ProfileKey("fan_curve", p))) ?? FanCurve.Default;

        var limits = new Dictionary<PowerLimit, int>();
        foreach (var r in ranges)
        {
            var stored = AppConfig.Get(AppConfig.ProfileKey(PowerLimits.Key(r.Id), p), int.MinValue);
            limits[r.Id] = stored == int.MinValue ? r.DefaultFor(mode) : r.Clamp(stored);
        }

        var nativeKey = AppConfig.ProfileKey("native", p);
        var useNative = AppConfig.Exists(nativeKey) ? AppConfig.Is(nativeKey) : probeNativeOk;

        return new FanProfile(mode, curve,
            AppConfig.Is(AppConfig.ProfileKey("fan_apply", p)),
            AppConfig.Is(AppConfig.ProfileKey("power_apply", p)),
            limits,
            mode != PerformanceMode.Custom && useNative);
    }

    public static void SaveCurve(PerformanceMode mode, IReadOnlyList<int> curve) =>
        AppConfig.Set(AppConfig.ProfileKey("fan_curve", ModeMapping.Key(mode)), FanCurve.Format(FanCurve.Normalize(curve)));

    public static void SaveLimit(PerformanceMode mode, PowerLimit id, int value) =>
        AppConfig.Set(AppConfig.ProfileKey(PowerLimits.Key(id), ModeMapping.Key(mode)), value);

    public static void SetApplyFans(PerformanceMode mode, bool on) => AppConfig.Set(AppConfig.ProfileKey("fan_apply", ModeMapping.Key(mode)), on);

    public static void SetApplyPower(PerformanceMode mode, bool on) => AppConfig.Set(AppConfig.ProfileKey("power_apply", ModeMapping.Key(mode)), on);

    public static void SetUseNative(PerformanceMode mode, bool on) => AppConfig.Set(AppConfig.ProfileKey("native", ModeMapping.Key(mode)), on);

    /// <summary>Reset one profile (D3): default curve, firmware limits, nothing applied.</summary>
    public static void Reset(PerformanceMode mode)
    {
        var p = ModeMapping.Key(mode);
        AppConfig.Remove(AppConfig.ProfileKey("fan_curve", p));
        AppConfig.Remove(AppConfig.ProfileKey("fan_apply", p));
        AppConfig.Remove(AppConfig.ProfileKey("power_apply", p));
        AppConfig.Remove(AppConfig.ProfileKey("native", p));
        foreach (var id in Enum.GetValues<PowerLimit>())
            AppConfig.Remove(AppConfig.ProfileKey(PowerLimits.Key(id), p));
    }

    /// <summary>
    /// The apply decision (pure):
    /// <list type="bullet">
    /// <item>Custom: firmware Custom (God Mode), plus the curve / limits that are ticked.</item>
    /// <item>Other mode, nothing ticked: just the firmware mode.</item>
    /// <item>Other mode with "Use native mode" (approach A): the firmware mode, then the ticked curve / limits on top.</item>
    /// <item>Other mode without it (approach B, virtual profile): firmware Custom with that mode's firmware limits
    /// (or the ticked ones) and the curve (or the default curve). The window still shows the mode the user picked.</item>
    /// </list>
    /// </summary>
    public static ApplyPlan Plan(FanProfile profile, IReadOnlyList<PowerLimitRange> ranges)
    {
        var mode = profile.Mode;
        var fan = profile.ApplyFans ? FanCurve.Normalize(profile.Curve) : null;
        var limits = profile.ApplyPower ? profile.Limits : new Dictionary<PowerLimit, int>();

        // Every limit written: the ticked values, otherwise the firmware default for the mode this stands in for.
        // Custom and virtual profiles always get a complete set, so whatever LLT or an earlier profile left in the
        // Custom registers never leaks into them.
        Dictionary<PowerLimit, int> Complete() => ranges.ToDictionary(r => r.Id,
            r => profile.ApplyPower && profile.Limits.TryGetValue(r.Id, out var v) ? v : r.DefaultFor(mode));

        if (mode == PerformanceMode.Custom)
            return new ApplyPlan(mode, PowerModeState.GodMode, fan ?? FanCurve.Default, Complete(), Virtual: false);

        if (!profile.IsCustomised)
            return new ApplyPlan(mode, ModeMapping.ToLenovo(mode), null, new Dictionary<PowerLimit, int>(), Virtual: false);

        if (profile.UseNativeMode)
            return new ApplyPlan(mode, ModeMapping.ToLenovo(mode), fan, limits, Virtual: false);

        return new ApplyPlan(mode, PowerModeState.GodMode, fan ?? FanCurve.Default, Complete(), Virtual: true);
    }
}
