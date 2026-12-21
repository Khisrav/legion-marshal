using System.Globalization;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;

namespace LegionMarshal.Core.Automation;

/// <summary>Performance mode for one power source: leave alone, the mode last used on that source, or a fixed mode.</summary>
public readonly record struct ModeRule(bool LastUsed, PerformanceMode? Mode)
{
    public static readonly ModeRule None = new(false, null);
    public static readonly ModeRule Last = new(true, null);

    public static ModeRule Parse(string? value) => value switch
    {
        "last" => Last,
        _ => new ModeRule(false, ModeMapping.ParseKey(value)),
    };

    public string Serialize() => LastUsed ? "last" : Mode is { } m ? ModeMapping.Key(m) : "none";

    /// <summary>The mode this rule asks for, or null to leave the mode alone.</summary>
    public PerformanceMode? Resolve(PerformanceMode? remembered) => LastUsed ? remembered : Mode;
}

/// <summary>Refresh rate for one power source while screen Auto is on: "none", "max", "low" or a rate in Hz.</summary>
public static class RefreshRule
{
    public const string None = "none";
    public const string Max = "max";
    public const string Low = "low";

    /// <summary>Without a stored rule: G-Helper's Auto (max on AC, 60 Hz on battery).</summary>
    public static string Default(bool onAc) => onAc ? Max : Low;

    /// <summary>The rate to set, or null when nothing has to change (rule "none", unknown rate, already there, single-rate panel).</summary>
    public static int? Resolve(string rule, IReadOnlyList<int> available, int current)
    {
        if (available.Count < 2) return null;
        int? target = rule switch
        {
            None => null,
            Max => available.Max(),
            Low => AutoSwitchPolicy.LowRefresh(available),
            _ => int.TryParse(rule, NumberStyles.None, CultureInfo.InvariantCulture, out var hz) && available.Contains(hz) ? hz : null,
        };
        return target == current ? null : target;
    }
}

public static class GpuRule
{
    /// <summary>GPU modes an automation may set. Ultimate is left out: it needs a restart.</summary>
    public static readonly IReadOnlyList<GpuMode> Allowed = [GpuMode.Eco, GpuMode.Standard, GpuMode.Optimized];

    public static GpuMode? Parse(string? value) =>
        Enum.TryParse<GpuMode>(value, ignoreCase: true, out var mode) && Allowed.Contains(mode) ? mode : null;

    /// <summary>The mode to set, or null. Never leaves Ultimate by itself (that also needs a restart), never acts on an unknown state.</summary>
    public static GpuMode? Resolve(GpuMode? rule, GpuMode? current) =>
        rule is null || current is null or GpuMode.Ultimate || rule == current ? null : rule;
}

/// <summary>What to do once Windows and LLT have settled after sleep.</summary>
public enum ResumeAction
{
    /// <summary>Nothing of ours was active and the mode is unchanged.</summary>
    None,
    /// <summary>The mode survived: write our curve and limits again.</summary>
    Rewrite,
    /// <summary>Custom was dropped to Balance for the sleep and never restored: select our mode again.</summary>
    SelectAgain,
    /// <summary>Someone picked another mode meanwhile (Fn+Q): show that one.</summary>
    Adopt,
}

public static class ResumePolicy
{
    /// <param name="before">Firmware mode before the sleep.</param>
    /// <param name="hasExtras">The active profile has a curve or limits of ours.</param>
    /// <param name="now">Firmware mode read after settling.</param>
    public static ResumeAction Decide(PowerModeState? before, bool hasExtras, PowerModeState now)
    {
        if (before is null) return ResumeAction.Adopt;
        if (now == before) return hasExtras ? ResumeAction.Rewrite : ResumeAction.None;
        return before == PowerModeState.GodMode && now == PowerModeState.Balance ? ResumeAction.SelectAgain : ResumeAction.Adopt;
    }
}

public static class FnQPolicy
{
    /// <summary>
    /// The mode an Fn+Q press means. A profile with a custom curve runs as firmware Custom, and from Custom the firmware
    /// always goes to Balance. Taken literally, single presses could never get from Turbo to Silent, so leaving such a
    /// profile for Balance counts as "next after the profile". Anything else (several quick presses) is taken as it is.
    /// </summary>
    /// <param name="left">The profile that was running as Custom, or null.</param>
    public static PerformanceMode? Target(PerformanceMode? left, PowerModeState landed)
    {
        if (left is null || landed != PowerModeState.Balance) return ModeMapping.FromLenovo(landed);
        return left switch
        {
            PerformanceMode.Silent => PerformanceMode.Balanced,
            PerformanceMode.Balanced => PerformanceMode.Turbo,
            PerformanceMode.Turbo or PerformanceMode.Extreme => PerformanceMode.Silent,
            _ => PerformanceMode.Balanced,
        };
    }
}

/// <summary>
/// Which mode the automations want, given power source changes, games and the user's own choices. Pure state machine.
/// Priority: the user's choice during a game, then the game rule, then the power source rule. When the game ends, the
/// mode from before comes back (or the new source's mode, if the charger was plugged in or out meanwhile).
/// Every method returns the mode to select, or null to leave it alone.
/// </summary>
public sealed class ModeAutomation
{
    private PerformanceMode? _before;
    private bool _userTookOver;

    public bool GameRunning { get; private set; }

    /// <summary>The game mode currently in force, or null.</summary>
    public PerformanceMode? GameMode { get; private set; }

    public PerformanceMode? GameStarted(PerformanceMode? gameRule, PerformanceMode? current)
    {
        GameRunning = true;
        _userTookOver = false;
        _before = current;
        GameMode = gameRule;
        return Unless(gameRule, current);
    }

    public PerformanceMode? GameStopped(PerformanceMode? current)
    {
        var restore = GameMode is not null && !_userTookOver ? _before : null;
        GameRunning = _userTookOver = false;
        GameMode = _before = null;
        return Unless(restore, current);
    }

    /// <param name="gameRule">Game rule for the new source.</param>
    /// <param name="sourceRule">Resolved mode rule for the new source.</param>
    public PerformanceMode? SourceChanged(PerformanceMode? gameRule, PerformanceMode? sourceRule, PerformanceMode? current)
    {
        if (!GameRunning || _userTookOver) return Unless(sourceRule, current);

        _before = sourceRule ?? (GameMode is null ? current : _before);
        var hadGameMode = GameMode is not null;
        GameMode = gameRule;
        return Unless(gameRule ?? (hadGameMode ? _before : sourceRule), current);
    }

    /// <summary>The user picked a mode (button, tray, Fn+Q): during a game that wins until the game ends.</summary>
    public void UserChose(PerformanceMode mode)
    {
        if (!GameRunning || GameMode is null || mode == GameMode) return;
        _userTookOver = true;
        GameMode = null;
    }

    private static PerformanceMode? Unless(PerformanceMode? target, PerformanceMode? current) => target == current ? null : target;
}

/// <summary>The automation settings in config.json. Everything is off until the user picks something.</summary>
public static class AutomationSettings
{
    private static string Source(bool onAc) => onAc ? "ac" : "battery";

    public static ModeRule Mode(bool onAc)
    {
        var stored = AppConfig.GetString($"auto_mode_{Source(onAc)}");
        // Phase 1 had one checkbox for both sources ("remember the last mode").
        return stored is null && AppConfig.Is(ConfigKeys.AutoModeSwitch) ? ModeRule.Last : ModeRule.Parse(stored);
    }

    public static void SetMode(bool onAc, ModeRule rule) => AppConfig.Set($"auto_mode_{Source(onAc)}", rule.Serialize());

    public static GpuMode? Gpu(bool onAc) => GpuRule.Parse(AppConfig.GetString($"auto_gpu_{Source(onAc)}"));

    public static void SetGpu(bool onAc, GpuMode? mode) =>
        AppConfig.Set($"auto_gpu_{Source(onAc)}", mode?.ToString().ToLowerInvariant() ?? "none");

    public static string Refresh(bool onAc) => AppConfig.GetString($"auto_screen_{Source(onAc)}") ?? RefreshRule.Default(onAc);

    public static void SetRefresh(bool onAc, string rule) => AppConfig.Set($"auto_screen_{Source(onAc)}", rule);

    public static PerformanceMode? Game(bool onAc) => ModeMapping.ParseKey(AppConfig.GetString($"game_mode_{Source(onAc)}"));

    public static void SetGame(bool onAc, PerformanceMode? mode) =>
        AppConfig.Set($"game_mode_{Source(onAc)}", mode is { } m ? ModeMapping.Key(m) : "none");

    public static bool WantsGames => Game(true) is not null || Game(false) is not null;

    /// <summary>On by default: "Apply" already promises the curve on every switch to a mode. Writes nothing unless something is ticked.</summary>
    public static bool FnQApply => AppConfig.Get("fnq_apply", 1) == 1;

    public static void SetFnQApply(bool on) => AppConfig.Set("fnq_apply", on);
}
