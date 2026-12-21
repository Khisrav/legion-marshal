using LegionMarshal.Core.Automation;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Services;
using LegionMarshal.Core.Tuning;
using LenovoLegionToolkit.Lib;
using Xunit;

namespace LegionMarshal.Core.Tests;

/// <summary>Phase 4 decisions: rules per power source, games, resume, Fn+Q. No hardware.</summary>
public sealed class AutomationTests
{
    private const PerformanceMode Silent = PerformanceMode.Silent, Balanced = PerformanceMode.Balanced, Turbo = PerformanceMode.Turbo;

    // ------------------------------------------------------------------ rules

    [Theory]
    [InlineData("none")]
    [InlineData("last")]
    [InlineData("silent")]
    [InlineData("custom")]
    public void Mode_rules_round_trip(string stored) => Assert.Equal(stored, ModeRule.Parse(stored).Serialize());

    [Fact]
    public void Unset_or_unknown_mode_rules_do_nothing()
    {
        Assert.Equal(ModeRule.None, ModeRule.Parse(null));
        Assert.Equal(ModeRule.None, ModeRule.Parse("ludicrous"));
        Assert.Null(ModeRule.None.Resolve(Turbo));
    }

    [Fact]
    public void Last_used_needs_a_remembered_mode_and_fixed_ignores_it()
    {
        Assert.Null(ModeRule.Last.Resolve(null));
        Assert.Equal(Silent, ModeRule.Last.Resolve(Silent));
        Assert.Equal(Turbo, ModeRule.Parse("turbo").Resolve(Silent));
    }

    [Theory]
    [InlineData("max", 60, 165)]
    [InlineData("low", 165, 60)]
    [InlineData("120", 60, 120)]
    [InlineData("120", 120, null)] // already there
    [InlineData("144", 60, null)]  // panel doesn't have it
    [InlineData("none", 60, null)]
    [InlineData("junk", 60, null)]
    public void Refresh_rules_resolve(string rule, int current, int? expected) =>
        Assert.Equal(expected, RefreshRule.Resolve(rule, [60, 120, 165], current));

    [Fact]
    public void Refresh_defaults_match_g_helper_and_single_rate_panels_are_left_alone()
    {
        Assert.Equal(165, RefreshRule.Resolve(RefreshRule.Default(onAc: true), [60, 165], 60));
        Assert.Equal(60, RefreshRule.Resolve(RefreshRule.Default(onAc: false), [60, 165], 165));
        Assert.Null(RefreshRule.Resolve("low", [165], 165));
        Assert.Null(RefreshRule.Resolve("max", [], 0));
    }

    [Fact]
    public void Gpu_rules_never_enter_or_leave_ultimate()
    {
        Assert.Null(GpuRule.Parse("ultimate"));
        Assert.Null(GpuRule.Resolve(GpuMode.Eco, GpuMode.Ultimate));
        Assert.Null(GpuRule.Resolve(GpuMode.Eco, null));
        Assert.Null(GpuRule.Resolve(GpuMode.Eco, GpuMode.Eco));
        Assert.Null(GpuRule.Resolve(null, GpuMode.Standard));
        Assert.Equal(GpuMode.Eco, GpuRule.Resolve(GpuRule.Parse("eco"), GpuMode.Optimized));
    }

    // ------------------------------------------------------------------ power source + games

    [Fact]
    public void Without_a_game_the_source_rule_decides()
    {
        var a = new ModeAutomation();
        Assert.Equal(Silent, a.SourceChanged(null, Silent, Turbo));
        Assert.Null(a.SourceChanged(null, Silent, Silent));
        Assert.Null(a.SourceChanged(Turbo, null, Balanced)); // a game rule alone does nothing without a game
    }

    [Fact]
    public void A_game_switches_and_the_mode_from_before_comes_back()
    {
        var a = new ModeAutomation();
        Assert.Equal(Turbo, a.GameStarted(Turbo, Balanced));
        Assert.Equal(Balanced, a.GameStopped(Turbo));
        Assert.Null(a.GameStopped(Balanced));
    }

    [Fact]
    public void A_game_without_a_rule_changes_nothing()
    {
        var a = new ModeAutomation();
        Assert.Null(a.GameStarted(null, Balanced));
        a.UserChose(Silent);
        Assert.Null(a.GameStopped(Silent));
    }

    [Fact]
    public void The_users_choice_during_a_game_wins_and_stays()
    {
        var a = new ModeAutomation();
        a.GameStarted(Turbo, Balanced);
        a.UserChose(Silent);
        Assert.Null(a.GameStopped(Silent));

        a.GameStarted(Turbo, Balanced);
        a.UserChose(Turbo); // the same mode is no objection
        Assert.Equal(Balanced, a.GameStopped(Turbo));
    }

    [Fact]
    public void Unplugging_during_a_game_uses_the_battery_game_rule_then_the_battery_mode()
    {
        var a = new ModeAutomation();
        a.GameStarted(Turbo, Turbo);
        Assert.Equal(Balanced, a.SourceChanged(Balanced, Silent, Turbo));
        Assert.Equal(Silent, a.GameStopped(Balanced));
    }

    [Fact]
    public void Unplugging_during_a_game_without_a_battery_game_rule_ends_the_game_mode()
    {
        var a = new ModeAutomation();
        a.GameStarted(Turbo, Balanced);
        Assert.Equal(Balanced, a.SourceChanged(null, null, Turbo));
        Assert.Null(a.GameStopped(Balanced));
    }

    [Fact]
    public void Plugging_in_during_a_game_starts_the_ac_game_mode()
    {
        var a = new ModeAutomation();
        Assert.Null(a.GameStarted(null, Silent));
        Assert.Equal(Turbo, a.SourceChanged(Turbo, null, Silent));
        Assert.Equal(Silent, a.GameStopped(Turbo));
    }

    // ------------------------------------------------------------------ resume

    [Theory]
    [InlineData(PowerModeState.GodMode, true, PowerModeState.GodMode, ResumeAction.Rewrite)]
    [InlineData(PowerModeState.GodMode, true, PowerModeState.Balance, ResumeAction.SelectAgain)]
    [InlineData(PowerModeState.GodMode, true, PowerModeState.Quiet, ResumeAction.Adopt)]
    [InlineData(PowerModeState.Quiet, false, PowerModeState.Quiet, ResumeAction.None)]
    [InlineData(PowerModeState.Performance, false, PowerModeState.Balance, ResumeAction.Adopt)]
    [InlineData(null, false, PowerModeState.Balance, ResumeAction.Adopt)]
    public void Resume_decision(PowerModeState? before, bool extras, PowerModeState now, ResumeAction expected) =>
        Assert.Equal(expected, ResumePolicy.Decide(before, extras, now));

    // ------------------------------------------------------------------ Fn+Q

    [Fact]
    public void Single_presses_reach_every_mode_when_all_run_as_custom()
    {
        var mode = Silent;
        var seen = new List<PerformanceMode>();
        for (var i = 0; i < 3; i++) seen.Add(mode = FnQPolicy.Target(mode, PowerModeState.Balance)!.Value);
        Assert.Equal([Balanced, Turbo, Silent], seen);
    }

    [Fact]
    public void Fn_q_from_a_firmware_mode_or_after_quick_presses_is_taken_as_it_is()
    {
        Assert.Equal(Balanced, FnQPolicy.Target(null, PowerModeState.Balance));
        Assert.Equal(Turbo, FnQPolicy.Target(Turbo, PowerModeState.Performance));
        Assert.Equal(PerformanceMode.Extreme, FnQPolicy.Target(Silent, PowerModeState.Extreme));
    }

    // ------------------------------------------------------------------ undervolt lock (log of 2026-12-17)

    [Fact]
    public void Only_mailbox_status_1_counts_as_a_bios_lock()
    {
        Assert.True(new MailboxResult(false, 1, 0, 0x100000000).IsLocked);
        Assert.False(new MailboxResult(false, 5, 0, 0).IsLocked);
        Assert.False(new MailboxResult(true, 0, -70, 0).IsLocked);
    }

    [Theory]
    [InlineData(UndervoltAvailability.Locked, true, false)]
    [InlineData(UndervoltAvailability.LockedAgain, true, false)]
    [InlineData(UndervoltAvailability.Unlocked, true, true)]
    [InlineData(UndervoltAvailability.NotIntel, false, false)]
    public void A_lock_keeps_the_tab_but_blocks_writes(UndervoltAvailability a, bool visible, bool canApply)
    {
        var s = new UndervoltStatus(a, "");
        Assert.Equal((visible, canApply), (s.Visible, s.CanApply));
    }
}
