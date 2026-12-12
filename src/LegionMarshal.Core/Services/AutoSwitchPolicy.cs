namespace LegionMarshal.Core.Services;

/// <summary>Pure decisions for the AC/battery automations. No I/O, unit-tested.</summary>
public static class AutoSwitchPolicy
{
    /// <summary>
    /// After a power-source change the firmware may change the mode by itself (e.g. drop Turbo on battery).
    /// Mode changes inside this window are not remembered as the user's choice for the new source.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Mode to apply after a power-source change (or at startup), or null to leave the mode alone:
    /// auto-switch off, nothing remembered for this source yet, or already in that mode.
    /// </summary>
    public static PerformanceMode? ModeForSource(bool enabled, bool onAc, PerformanceMode? acMode,
        PerformanceMode? batteryMode, PerformanceMode? current)
    {
        if (!enabled) return null;
        var target = onAc ? acMode : batteryMode;
        if (target is null || target == current) return null;
        return target;
    }

    /// <summary>Whether a mode change should be remembered as the choice for the current power source.</summary>
    public static bool ShouldRemember(bool enabled, bool userClicked, DateTime? lastSourceChange, DateTime now)
    {
        if (!enabled) return false;
        if (userClicked) return true;
        return lastSourceChange is null || now - lastSourceChange.Value >= SettleTime;
    }

    /// <summary>The "60 Hz" rate: 60 if the panel offers it, otherwise its lowest rate.</summary>
    public static int LowRefresh(IReadOnlyList<int> available)
    {
        if (available.Count == 0) return 60;
        return available.Contains(60) ? 60 : available.Min();
    }

    /// <summary>Screen Auto (G-Helper): max rate on AC, 60 Hz on battery. Null = nothing to change.</summary>
    public static int? RefreshForSource(bool auto, bool onAc, IReadOnlyList<int> available, int current)
    {
        if (!auto || available.Count < 2) return null;
        var target = onAc ? available.Max() : LowRefresh(available);
        return target == current ? null : target;
    }
}
