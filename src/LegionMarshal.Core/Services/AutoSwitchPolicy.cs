namespace LegionMarshal.Core.Services;

/// <summary>Pure decisions for the AC/battery automations. No I/O, unit-tested.</summary>
public static class AutoSwitchPolicy
{
    /// <summary>
    /// After a power-source change the firmware may change the mode by itself (e.g. drop Turbo on battery).
    /// Mode changes inside this window are not remembered as the user's choice for the new source.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(10);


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
}
