using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;
using Xunit;

namespace LegionMarshal.Core.Tests;

/// <summary>Phase 1 pure logic: mode mapping and the AC/battery automation decisions. No hardware.</summary>
public sealed class MainWindowLogicTests
{
    // ------------------------------------------------------------------ performance modes

    [Theory]
    [InlineData(PerformanceMode.Silent, PowerModeState.Quiet)]
    [InlineData(PerformanceMode.Balanced, PowerModeState.Balance)]
    [InlineData(PerformanceMode.Turbo, PowerModeState.Performance)] // D1: Turbo = Performance, not Extreme
    [InlineData(PerformanceMode.Extreme, PowerModeState.Extreme)]
    [InlineData(PerformanceMode.Custom, PowerModeState.GodMode)]
    public void Performance_modes_map_both_ways(PerformanceMode mode, PowerModeState lenovo)
    {
        Assert.Equal(lenovo, ModeMapping.ToLenovo(mode));
        Assert.Equal(mode, ModeMapping.FromLenovo(lenovo));
    }

    [Theory]
    [InlineData(ThermalModeState.Quiet, PerformanceMode.Silent)]
    [InlineData(ThermalModeState.Balance, PerformanceMode.Balanced)]
    [InlineData(ThermalModeState.Performance, PerformanceMode.Turbo)]
    [InlineData(ThermalModeState.Extreme, PerformanceMode.Extreme)]
    [InlineData(ThermalModeState.GodMode, PerformanceMode.Custom)]
    public void Thermal_mode_events_map_to_modes(ThermalModeState thermal, PerformanceMode mode) =>
        Assert.Equal(mode, ModeMapping.FromThermal(thermal));

    [Fact]
    public void Unknown_firmware_values_map_to_null()
    {
        Assert.Null(ModeMapping.FromThermal(ThermalModeState.Unknown));
        Assert.Null(ModeMapping.FromLenovo((PowerModeState)77));
    }

    [Fact]
    public void Mode_keys_round_trip_and_reject_garbage()
    {
        foreach (var mode in Enum.GetValues<PerformanceMode>())
            Assert.Equal(mode, ModeMapping.ParseKey(ModeMapping.Key(mode)));

        Assert.Equal("turbo", ModeMapping.Key(PerformanceMode.Turbo));
        Assert.Equal(PerformanceMode.Silent, ModeMapping.ParseKey("SILENT"));
        Assert.Null(ModeMapping.ParseKey(null));
        Assert.Null(ModeMapping.ParseKey("ludicrous"));
        Assert.Null(ModeMapping.ParseKey("42"));
    }

    // ------------------------------------------------------------------ GPU modes

    [Theory]
    [InlineData(GpuMode.Eco, HybridModeState.OnIGPUOnly)]
    [InlineData(GpuMode.Standard, HybridModeState.On)]
    [InlineData(GpuMode.Optimized, HybridModeState.OnAuto)]
    [InlineData(GpuMode.Ultimate, HybridModeState.Off)]
    public void Gpu_modes_map_both_ways(GpuMode mode, HybridModeState lenovo)
    {
        Assert.Equal(lenovo, ModeMapping.ToLenovo(mode));
        Assert.Equal(mode, ModeMapping.FromLenovo(lenovo));
    }

    [Fact]
    public void Uma_is_not_offered() => Assert.Null(ModeMapping.FromLenovo(HybridModeState.UMA));

    [Theory]
    [InlineData(GpuMode.Standard, GpuMode.Ultimate, true)]
    [InlineData(GpuMode.Ultimate, GpuMode.Eco, true)]
    [InlineData(GpuMode.Eco, GpuMode.Standard, false)]
    [InlineData(GpuMode.Optimized, GpuMode.Eco, false)]
    [InlineData(GpuMode.Ultimate, GpuMode.Ultimate, false)]
    public void Only_ultimate_switches_need_a_restart(GpuMode from, GpuMode to, bool restart) =>
        Assert.Equal(restart, ModeMapping.RequiresRestart(from, to));

    // ------------------------------------------------------------------ battery

    [Theory]
    [InlineData(0, BatteryChargeMode.Conservation, BatteryState.Conservation)]
    [InlineData(1, BatteryChargeMode.Normal, BatteryState.Normal)]
    [InlineData(2, BatteryChargeMode.Rapid, BatteryState.RapidCharge)]
    public void Battery_slider_positions_map_to_lenovo_modes(int slider, BatteryChargeMode mode, BatteryState lenovo)
    {
        Assert.Equal(mode, ModeMapping.FromSlider(slider));
        Assert.Equal(slider, ModeMapping.ToSlider(mode));
        Assert.Equal(lenovo, ModeMapping.ToLenovo(mode));
        Assert.Equal(mode, ModeMapping.FromLenovo(lenovo));
    }

    [Fact]
    public void Battery_slider_clamps_out_of_range_positions()
    {
        Assert.Equal(BatteryChargeMode.Conservation, ModeMapping.FromSlider(-3));
        Assert.Equal(BatteryChargeMode.Rapid, ModeMapping.FromSlider(9));
    }

    [Theory]
    [InlineData(-18400, -18.4)]
    [InlineData(58612, 58.6)]
    [InlineData(0, 0.0)]
    public void Battery_rate_converts_milliwatts_to_watts(int mw, double watts) =>
        Assert.Equal(watts, BatteryService.ToWatts(mw));

    [Fact]
    public void Battery_rate_unknown_marker_is_null() => Assert.Null(BatteryService.ToWatts(int.MinValue));

    // ------------------------------------------------------------------ toggles + sensors

    [Theory]
    [InlineData("Off", "Off")]
    [InlineData("OnWhenSleeping", "On when sleeping")]
    [InlineData("OnAlways", "On always")]
    [InlineData("AcAdapter", "AC adapter")]
    [InlineData("AcAdapterAndUsbPowerDelivery", "AC adapter + USB-C PD")]
    [InlineData("High", "High")]
    public void Toggle_labels_are_readable(string value, string label) => Assert.Equal(label, ModeMapping.ToggleLabel(value));

    [Fact]
    public void Toggle_state_on_means_any_value_but_off()
    {
        var usb = new DeviceToggleState(ToggleId.AlwaysOnUsb, ["Off", "OnWhenSleeping", "OnAlways"], ["Off", "On when sleeping", "On always"], 1);
        Assert.True(usb.IsOn);
        Assert.False((usb with { Index = 0 }).IsOn);
        Assert.False((usb with { Index = -1 }).IsOn);
    }

    [Theory]
    [InlineData(0, null)]      // EC reports 0 while the dGPU is off (Eco)
    [InlineData(-1, null)]
    [InlineData(55, 55)]
    [InlineData(127, null)]    // 127 = unused sensor slot
    public void Sensor_temperatures_drop_impossible_values(int raw, int? expected) => Assert.Equal(expected, SensorService.Temp(raw));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2300, 2300)]
    [InlineData(-5, null)]
    [InlineData(65535, null)]
    public void Fan_speeds_drop_impossible_values(int raw, int? expected) => Assert.Equal(expected, SensorService.Rpm(raw));

    // ------------------------------------------------------------------ auto-switch (performance mode)

    [Fact]
    public void Auto_switch_off_never_changes_the_mode() =>
        Assert.Null(AutoSwitchPolicy.ModeForSource(false, onAc: false, PerformanceMode.Turbo, PerformanceMode.Silent, PerformanceMode.Turbo));

    [Fact]
    public void Auto_switch_applies_the_mode_remembered_for_the_new_source()
    {
        Assert.Equal(PerformanceMode.Silent,
            AutoSwitchPolicy.ModeForSource(true, onAc: false, PerformanceMode.Turbo, PerformanceMode.Silent, PerformanceMode.Turbo));
        Assert.Equal(PerformanceMode.Turbo,
            AutoSwitchPolicy.ModeForSource(true, onAc: true, PerformanceMode.Turbo, PerformanceMode.Silent, PerformanceMode.Silent));
    }

    [Fact]
    public void Auto_switch_does_nothing_without_a_remembered_mode_or_when_already_there()
    {
        Assert.Null(AutoSwitchPolicy.ModeForSource(true, onAc: false, PerformanceMode.Turbo, null, PerformanceMode.Turbo));
        Assert.Null(AutoSwitchPolicy.ModeForSource(true, onAc: true, PerformanceMode.Turbo, PerformanceMode.Silent, PerformanceMode.Turbo));
    }

    [Fact]
    public void Unknown_current_mode_still_applies_the_remembered_one() =>
        Assert.Equal(PerformanceMode.Balanced, AutoSwitchPolicy.ModeForSource(true, onAc: true, PerformanceMode.Balanced, null, null));

    [Fact]
    public void Clicks_are_remembered_only_when_auto_switch_is_on()
    {
        var now = new DateTime(2026, 12, 11, 12, 0, 0);
        Assert.True(AutoSwitchPolicy.ShouldRemember(true, userClicked: true, now.AddSeconds(-1), now));
        Assert.False(AutoSwitchPolicy.ShouldRemember(false, userClicked: true, null, now));
    }

    [Fact]
    public void Firmware_mode_changes_right_after_plugging_in_or_out_are_not_remembered()
    {
        var now = new DateTime(2026, 12, 11, 12, 0, 0);
        Assert.False(AutoSwitchPolicy.ShouldRemember(true, userClicked: false, now.AddSeconds(-2), now));
        Assert.True(AutoSwitchPolicy.ShouldRemember(true, userClicked: false, now - AutoSwitchPolicy.SettleTime, now));
        Assert.True(AutoSwitchPolicy.ShouldRemember(true, userClicked: false, null, now)); // Fn+Q, no source change this session
    }

    // ------------------------------------------------------------------ screen Auto

    [Fact]
    public void Screen_auto_picks_max_on_ac_and_60_on_battery()
    {
        int[] rates = [60, 165];
        Assert.Equal(165, AutoSwitchPolicy.RefreshForSource(true, onAc: true, rates, 60));
        Assert.Equal(60, AutoSwitchPolicy.RefreshForSource(true, onAc: false, rates, 165));
    }

    [Fact]
    public void Screen_auto_does_nothing_when_off_already_right_or_single_rate()
    {
        int[] rates = [60, 165];
        Assert.Null(AutoSwitchPolicy.RefreshForSource(false, onAc: false, rates, 165));
        Assert.Null(AutoSwitchPolicy.RefreshForSource(true, onAc: true, rates, 165));
        Assert.Null(AutoSwitchPolicy.RefreshForSource(true, onAc: false, [165], 165));
        Assert.Null(AutoSwitchPolicy.RefreshForSource(true, onAc: false, [], 0));
    }

    [Fact]
    public void Low_refresh_falls_back_to_the_lowest_rate_without_60()
    {
        Assert.Equal(60, AutoSwitchPolicy.LowRefresh([48, 60, 240]));
        Assert.Equal(90, AutoSwitchPolicy.LowRefresh([90, 144]));
        Assert.Equal(90, AutoSwitchPolicy.RefreshForSource(true, onAc: false, [90, 144], 144));
    }

    [Fact]
    public void Screen_state_exposes_low_max_and_switchability()
    {
        var s = new ScreenState(165, [60, 120, 165], Auto: false, Overdrive: null);
        Assert.Equal(60, s.LowHz);
        Assert.Equal(165, s.MaxHz);
        Assert.True(s.CanSwitchRate);
        Assert.False((s with { AvailableHz = [165] }).CanSwitchRate);
    }
}
