using System.Globalization;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Services;

namespace LegionMarshal.Core.Tuning;

/// <summary>CPU core and cache voltage offsets in mV (0 = stock, negative = undervolt).</summary>
public sealed record UndervoltValues(int CoreMv, int CacheMv)
{
    public static readonly UndervoltValues Stock = new(0, 0);

    public bool IsStock => CoreMv == 0 && CacheMv == 0;

    public UndervoltValues Clamped() => new(UndervoltLimits.Clamp(CoreMv), UndervoltLimits.Clamp(CacheMv));

    /// <summary>Config text "core,cache", e.g. "-50,-50".</summary>
    public string Format() => string.Create(CultureInfo.InvariantCulture, $"{CoreMv},{CacheMv}");

    public static UndervoltValues? Parse(string? text)
    {
        var parts = text?.Split(',');
        if (parts is not { Length: 2 }) return null;
        return int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var core)
               && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var cache)
            ? new UndervoltValues(core, cache).Clamped()
            : null;
    }

    public override string ToString() => $"core {CoreMv} mV, cache {CacheMv} mV";
}

public static class UndervoltLimits
{
    public const int Min = -150;
    public const int Max = 0;

    public static int Clamp(int mv) => Math.Clamp(mv, Min, Max);
}

/// <summary>What the Advanced tab stores for one performance mode.</summary>
public sealed record UndervoltProfile(PerformanceMode Mode, UndervoltValues Values, bool Apply, UndervoltValues? Confirmed)
{
    /// <summary>What should be active in this mode: the edited values when Apply is ticked, otherwise stock.</summary>
    public UndervoltValues Target => Apply ? Values : UndervoltValues.Stock;
}

/// <summary>
/// Per-mode config keys (G-Helper style): uv_core_turbo, uv_cache_turbo, uv_apply_turbo, and uv_ok_turbo = the last
/// values that ran 30 s without a crash ("core,cache").
/// </summary>
public static class UndervoltProfiles
{
    public static UndervoltProfile Load(PerformanceMode mode)
    {
        var p = ModeMapping.Key(mode);
        var values = new UndervoltValues(
            UndervoltLimits.Clamp(AppConfig.Get(AppConfig.ProfileKey("uv_core", p), 0)),
            UndervoltLimits.Clamp(AppConfig.Get(AppConfig.ProfileKey("uv_cache", p), 0)));
        return new UndervoltProfile(mode, values,
            AppConfig.Is(AppConfig.ProfileKey("uv_apply", p)),
            UndervoltValues.Parse(AppConfig.GetString(AppConfig.ProfileKey("uv_ok", p))));
    }

    public static void SaveValues(PerformanceMode mode, UndervoltValues values)
    {
        var p = ModeMapping.Key(mode);
        var v = values.Clamped();
        AppConfig.Set(AppConfig.ProfileKey("uv_core", p), v.CoreMv);
        AppConfig.Set(AppConfig.ProfileKey("uv_cache", p), v.CacheMv);
    }

    public static void SetApply(PerformanceMode mode, bool on) => AppConfig.Set(AppConfig.ProfileKey("uv_apply", ModeMapping.Key(mode)), on);

    public static void SetConfirmed(PerformanceMode mode, UndervoltValues values) =>
        AppConfig.Set(AppConfig.ProfileKey("uv_ok", ModeMapping.Key(mode)), values.Format());

    public static void Reset(PerformanceMode mode)
    {
        var p = ModeMapping.Key(mode);
        foreach (var key in new[] { "uv_core", "uv_cache", "uv_apply" })
            AppConfig.Remove(AppConfig.ProfileKey(key, p));
    }
}

/// <summary>An undervolt that has been written but has not yet run 30 s without a crash (the crash flag's content).</summary>
public sealed record UndervoltTrial(PerformanceMode Mode, UndervoltValues Values, DateTime StartedUtc)
{
    public string Serialize() => string.Create(CultureInfo.InvariantCulture,
        $"{ModeMapping.Key(Mode)};{Values.Format()};{StartedUtc:O}");

    public static UndervoltTrial? Parse(string? text)
    {
        var parts = text?.Trim().Split(';');
        if (parts is not { Length: 3 }) return null;
        if (ModeMapping.ParseKey(parts[0]) is not { } mode || UndervoltValues.Parse(parts[1]) is not { } values) return null;
        if (!DateTime.TryParse(parts[2], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var started)) return null;
        return new UndervoltTrial(mode, values, started.ToUniversalTime());
    }
}

public enum UndervoltStartup
{
    /// <summary>No crash flag: apply the current mode as usual.</summary>
    Normal,
    /// <summary>A crash flag was left behind: the last run died within 30 s of an undervolt. Reset to stock and tell the user.</summary>
    CrashRecovery,
}

/// <summary>
/// The undervolt safety rules (pure, unit-tested):
/// <list type="bullet">
/// <item>A value that is not stock and not the mode's confirmed value is a trial: the crash flag is written (and
/// flushed) before the MSR write, and cleared once it has run <see cref="TrialPeriod"/> without a crash; only then
/// does it become the mode's confirmed value.</item>
/// <item>A crash flag found at start means the last run died during a trial (BSOD, freeze, power loss, kill):
/// stock voltages, Apply unticked for that mode, a message to the user.</item>
/// <item>A normal Quit during a trial clears the flag but does not confirm the value.</item>
/// </list>
/// </summary>
public static class UndervoltSafety
{
    public static readonly TimeSpan TrialPeriod = TimeSpan.FromSeconds(30);

    public static bool NeedsTrial(UndervoltValues target, UndervoltValues? confirmed) =>
        !target.IsStock && target != confirmed;

    public static bool HasSurvived(UndervoltTrial trial, DateTime nowUtc) => nowUtc - trial.StartedUtc >= TrialPeriod;

    public static UndervoltStartup OnStartup(UndervoltTrial? flag) => flag is null ? UndervoltStartup.Normal : UndervoltStartup.CrashRecovery;

    /// <summary>What to show for the mode after a crash: its confirmed values (if any) with Apply unticked.</summary>
    public static UndervoltValues AfterCrash(UndervoltProfile profile) => profile.Confirmed ?? UndervoltValues.Stock;

    /// <summary>The written value matches the target if the mailbox read-back is within 1 mV (1/1024 V rounding).</summary>
    public static bool Matches(int writtenMv, int readMv) => Math.Abs(writtenMv - readMv) <= 1;
}

/// <summary>
/// The crash flag: one small file, written with write-through and flushed to disk before the undervolt is written,
/// so it survives a blue screen a few milliseconds later.
/// </summary>
public sealed class CrashFlagStore(string path)
{
    public string FilePath => path;

    public UndervoltTrial? Read()
    {
        try
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path);
            return UndervoltTrial.Parse(text) ?? new UndervoltTrial(PerformanceMode.Balanced, UndervoltValues.Stock, DateTime.MinValue.ToUniversalTime());
        }
        catch
        {
            return null;
        }
    }

    public void Write(UndervoltTrial trial)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var bytes = System.Text.Encoding.UTF8.GetBytes(trial.Serialize());
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    public void Clear()
    {
        try { File.Delete(path); }
        catch { /* best effort; a stale flag only means one extra stock start */ }
    }
}
