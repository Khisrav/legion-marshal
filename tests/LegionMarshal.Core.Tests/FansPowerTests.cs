using LegionMarshal.Core.Fans;
using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;
using Xunit;

namespace LegionMarshal.Core.Tests;

/// <summary>Phase 2 pure logic: fan curves, power-limit parsing, apply plans, safety guard, probe verdicts.</summary>
public sealed class FansPowerTests
{
    // ------------------------------------------------------------------ fan curve

    [Fact]
    public void Default_curve_is_the_identity_table_and_valid()
    {
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10], FanCurve.Default);
        Assert.True(FanCurve.IsValid(FanCurve.Default));
    }

    [Fact]
    public void Zero_is_allowed_unlike_llt()
    {
        int[] silent = [0, 0, 0, 1, 2, 3, 4, 6, 8, 10];
        Assert.True(FanCurve.IsValid(silent));
        Assert.True(FanCurve.IsBelowDefault(silent));
    }

    [Theory]
    [InlineData(new[] { 1, 2, 3 })]                                // too short
    [InlineData(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 11 })]           // above 10
    [InlineData(new[] { -1, 2, 3, 4, 5, 6, 7, 8, 9, 10 })]          // negative
    [InlineData(new[] { 1, 2, 3, 4, 3, 6, 7, 8, 9, 10 })]           // decreasing
    public void Invalid_curves_are_rejected(int[] curve) => Assert.False(FanCurve.IsValid(curve));

    [Fact]
    public void Normalize_clamps_and_removes_dips()
    {
        Assert.Equal([0, 2, 2, 4, 5, 6, 7, 8, 9, 10], FanCurve.Normalize([-3, 2, 1, 4, 5, 6, 7, 8, 9, 12]));
    }

    [Fact]
    public void Dragging_a_point_pushes_neighbours_like_g_helper()
    {
        var up = FanCurve.SetPoint(FanCurve.Default, 2, 8);   // step 3 to level 8
        Assert.Equal([1, 2, 8, 8, 8, 8, 8, 8, 9, 10], up);
        var down = FanCurve.SetPoint(FanCurve.Default, 7, 2); // step 8 to level 2
        Assert.Equal([1, 2, 2, 2, 2, 2, 2, 2, 9, 10], down);
        Assert.True(FanCurve.IsValid(up) && FanCurve.IsValid(down));
    }

    [Fact]
    public void Shift_moves_every_point_and_stays_valid()
    {
        Assert.Equal([0, 0, 1, 2, 3, 4, 5, 6, 7, 8], FanCurve.Shift(FanCurve.Default, -2));
        Assert.Equal([4, 5, 6, 7, 8, 9, 10, 10, 10, 10], FanCurve.Shift(FanCurve.Default, 3));
    }

    [Fact]
    public void Curves_round_trip_through_config_text()
    {
        int[] curve = [0, 1, 1, 2, 4, 6, 7, 8, 10, 10];
        Assert.Equal(curve, FanCurve.Parse(FanCurve.Format(curve)));
        Assert.Null(FanCurve.Parse("1,2,3"));
        Assert.Null(FanCurve.Parse("5,4,3,2,1,0,0,0,0,0"));
        Assert.Null(FanCurve.Parse(null));
    }

    [Fact]
    public void Firmware_bytes_match_llts_fan_table_layout()
    {
        int[] curve = [0, 1, 2, 3, 4, 6, 7, 8, 10, 10];
        var llt = new FanTable(curve.Select(v => (ushort)v).ToArray()).GetBytes();
        Assert.Equal(llt, FanCurve.ToFirmwareBytes(curve));
        Assert.Equal(2, FanCurve.ToFirmwareBytes(curve, fsid: 2)[1]);
        Assert.Throws<ArgumentException>(() => FanCurve.ToFirmwareBytes([5, 4, 3, 2, 1, 0, 0, 0, 0, 0]));
    }

    [Fact]
    public void Llt_store_copy_is_raised_to_llts_minimum()
    {
        Assert.Equal([1, 1, 1, 1, 1, 1, 2, 4, 6, 8], FanCurve.AtLeast([0, 0, 0, 0, 1, 1, 2, 4, 6, 8], FanCurve.LltMinimum));
    }

    [Fact]
    public void Probe_a_curve_is_never_below_the_default()
    {
        var probe = FanCurve.HigherOnly(6);
        Assert.Equal([6, 6, 6, 6, 6, 6, 7, 8, 9, 10], probe);
        Assert.False(FanCurve.IsBelowDefault(probe));
    }

    // ------------------------------------------------------------------ power limits (16IAX10 data)

    private static IReadOnlyList<PowerLimitRange> Ranges => PowerLimits.Parse(SampleData.Legion16Iax10Capabilities);

    [Fact]
    public void Only_adjustable_limits_are_offered()
    {
        Assert.Equal(
            [PowerLimit.Pl1, PowerLimit.Pl2, PowerLimit.CrossLoad, PowerLimit.CpuTempLimit, PowerLimit.GpuTempLimit, PowerLimit.GpuTppOffset],
            Ranges.Select(r => r.Id).ToArray()); // cTGP, Dynamic Boost, GPU->CPU boost, PL1 tau are fixed (F5)
    }

    [Fact]
    public void Ranges_and_per_mode_defaults_come_from_capability_data()
    {
        var pl2 = Ranges.Single(r => r.Id == PowerLimit.Pl2);
        Assert.Equal((60, 195, 1), (pl2.Min, pl2.Max, pl2.Step));
        Assert.Equal(65, pl2.DefaultFor(PerformanceMode.Silent));
        Assert.Equal(125, pl2.DefaultFor(PerformanceMode.Balanced));
        Assert.Equal(185, pl2.DefaultFor(PerformanceMode.Turbo));
        Assert.Equal(190, pl2.DefaultFor(PerformanceMode.Extreme));

        var pl1 = Ranges.Single(r => r.Id == PowerLimit.Pl1);
        Assert.Equal(120, pl1.DefaultFor(PerformanceMode.Turbo));
        Assert.Equal(135, pl1.Clamp(400));
        Assert.Equal(50, pl1.Clamp(0));
    }

    [Fact]
    public void Raw_ids_clear_the_mode_byte_like_llt()
    {
        Assert.Equal(0x0102_0000u, PowerLimits.RawId(PowerLimit.Pl1));
        Assert.Equal(0x0204_0000u, PowerLimits.RawId(PowerLimit.GpuTppOffset));
    }

    [Fact]
    public void Chart_uses_the_sensor_whose_thresholds_are_in_use()
    {
        var fans = SampleData.Legion16Iax10Fans;
        Assert.Equal(2, fans.Count);
        var cpu = fans[0];
        Assert.Equal(("CPU", 1, 4), (cpu.Name, cpu.FanId, cpu.SensorId)); // sensor 1 has six unused (127) steps
        Assert.Equal(90, cpu.Temps[9]);
        Assert.Equal(0, cpu.RpmFor(0));
        Assert.Equal(1700, cpu.RpmFor(1));
        Assert.Equal(5100, cpu.RpmFor(10));
        Assert.Equal(("GPU", 5, 77), (fans[1].Name, fans[1].SensorId, fans[1].Temps[9]));
    }

    [Fact]
    public void Cpu_fan_also_follows_the_chipset_sensor_on_its_first_four_steps()
    {
        // The 2026-12-12 report: fans ramped at CPU 45-48 °C with [0,0,3,4,...]. Sensor 1 (PCH) reaches steps 3-4 at 44/47 °C.
        var cpu = SampleData.Legion16Iax10Fans[0];
        Assert.Equal([4, 1], cpu.Sensors.Select(s => s.SensorId).ToArray());
        Assert.Equal(("CPU", "PCH"), (cpu.Sensors[0].Name, cpu.Sensors[1].Name));
        Assert.Equal(new int?[] { 37, 41, 44, 47, null, null, null, null, null, null }, cpu.Sensors[1].Temps.ToArray());
        Assert.Equal("CPU ≥ 65°C or PCH ≥ 44°C", cpu.StepTrigger(2));
        Assert.Equal("CPU ≥ 71°C", cpu.StepTrigger(6));
        Assert.Equal("GPU ≥ 77°C", SampleData.Legion16Iax10Fans[1].StepTrigger(9));
    }

    [Fact]
    public void Idle_steps_are_merged_so_the_chipset_cannot_change_the_fan_speed()
    {
        var fans = SampleData.Legion16Iax10Fans;
        var idle = FanCurve.IdleSteps(fans);
        Assert.Equal(4, idle); // CPU 65 °C x5, GPU 53 °C x6: steps 1-4 only differ for the PCH

        var curve = FanCurve.FlattenIdle([0, 0, 3, 4, 5, 6, 7, 8, 9, 10], idle);
        Assert.Equal([0, 0, 0, 0, 5, 6, 7, 8, 9, 10], curve);
        Assert.True(FanCurve.IsValid(curve));

        // Every step the PCH can reach has the same level, whatever its temperature.
        var pch = fans[0].Sensors.Single(s => s.Name == "PCH");
        Assert.Single(curve.Where((_, i) => pch.Temps[i] is not null).Distinct());
    }

    [Fact]
    public void Fan_starts_and_stops_are_described_with_the_temperatures()
    {
        var off = new SensorReading(43, null, 0, 0, null, new BatteryStatus(67, -15, false), 36);
        var on = off with { CpuFanRpm = 1700, GpuFanRpm = 1700, PchTempC = 37 };
        Assert.Equal("FANS STARTED: CPU fan 0 -> 1700 RPM, GPU fan 0 -> 1700 RPM; CPU 43 -> 43 C, GPU - -> - C, PCH 36 -> 37 C",
            FanControlService.DescribeFanChange(off, on));
        Assert.StartsWith("FANS STOPPED", FanControlService.DescribeFanChange(on, off));
        Assert.Null(FanControlService.DescribeFanChange(null, on));
        Assert.Null(FanControlService.DescribeFanChange(on, on with { CpuFanRpm = 1900 }));
        Assert.Null(FanControlService.DescribeFanChange(off, on with { CpuFanRpm = null, GpuFanRpm = null })); // failed read
    }

    [Fact]
    public void Distinct_first_thresholds_leave_the_curve_alone()
    {
        var rpm = Enumerable.Repeat((ushort)2000, 10).ToArray();
        var fans = FanControlService.BuildFans([(255, 1, 4, rpm, [40, 45, 50, 55, 60, 65, 70, 75, 80, 90])]);
        Assert.Equal(0, FanCurve.IdleSteps(fans));
        Assert.Equal(0, FanCurve.IdleSteps([]));
        Assert.Equal(FanCurve.Default, FanCurve.FlattenIdle(FanCurve.Default, 0));
    }

    [Fact]
    public void Guard_watches_the_chipset_too()
    {
        var g = new SafetyGuardPolicy(95, 85, pchHot: 80);
        g.Next(50, 40, 81);
        Assert.Equal(GuardAction.Engage, g.Next(50, 40, 82));
        Assert.Equal(GuardAction.None, g.Next(50, 40, 75)); // not 10 °C below 80 yet
        Assert.Equal(GuardAction.None, g.Next(50, 40, 70));    // first cool sample
        Assert.Equal(GuardAction.Release, g.Next(50, 40, 69)); // second one releases
    }

    // ------------------------------------------------------------------ apply plans

    private static FanProfile Profile(PerformanceMode mode, bool fans = false, bool power = false, bool native = true, int[]? curve = null) =>
        new(mode, curve ?? [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], fans, power,
            Ranges.ToDictionary(r => r.Id, r => r.Id == PowerLimit.Pl1 ? 99 : r.DefaultFor(mode)), native);

    [Fact]
    public void Plain_mode_writes_nothing_extra()
    {
        var plan = FanProfiles.Plan(Profile(PerformanceMode.Silent), Ranges);
        Assert.Equal(PowerModeState.Quiet, plan.FirmwareMode);
        Assert.False(plan.HasExtras);
        Assert.False(plan.Virtual);
    }

    [Fact]
    public void Native_mode_writes_only_the_ticked_parts_on_top()
    {
        var plan = FanProfiles.Plan(Profile(PerformanceMode.Turbo, fans: true), Ranges);
        Assert.Equal(PowerModeState.Performance, plan.FirmwareMode);
        Assert.Equal([0, 1, 2, 3, 4, 5, 6, 7, 8, 9], plan.FanTable!);
        Assert.Empty(plan.Limits);
        Assert.False(plan.Virtual);
    }

    [Fact]
    public void Virtual_profile_runs_as_custom_with_that_modes_limits()
    {
        var plan = FanProfiles.Plan(Profile(PerformanceMode.Silent, fans: true, native: false), Ranges);
        Assert.Equal(PowerModeState.GodMode, plan.FirmwareMode);
        Assert.True(plan.Virtual);
        Assert.Equal(55, plan.Limits[PowerLimit.Pl1]);  // Quiet default, power not ticked
        Assert.Equal(65, plan.Limits[PowerLimit.Pl2]);
        Assert.Equal(6, plan.Limits.Count);

        var withPower = FanProfiles.Plan(Profile(PerformanceMode.Silent, power: true, native: false), Ranges);
        Assert.Equal(99, withPower.Limits[PowerLimit.Pl1]);   // ticked value wins
        Assert.Equal(FanCurve.Default, withPower.FanTable!);  // fans not ticked: firmware default curve
    }

    [Fact]
    public void Custom_always_gets_a_complete_deterministic_set()
    {
        var plan = FanProfiles.Plan(Profile(PerformanceMode.Custom, native: true), Ranges);
        Assert.Equal(PowerModeState.GodMode, plan.FirmwareMode);
        Assert.False(plan.Virtual);
        Assert.Equal(FanCurve.Default, plan.FanTable!);
        Assert.Equal(70, plan.Limits[PowerLimit.Pl1]); // Custom (0xFF) default
        Assert.Equal(6, plan.Limits.Count);
    }

    // ------------------------------------------------------------------ safety guard

    [Fact]
    public void Guard_needs_two_hot_samples_in_a_row()
    {
        var g = new SafetyGuardPolicy(95, 85);
        Assert.Equal(GuardAction.None, g.Next(96, 60));
        Assert.Equal(GuardAction.None, g.Next(80, 60)); // streak broken
        Assert.Equal(GuardAction.None, g.Next(96, 60));
        Assert.Equal(GuardAction.Engage, g.Next(97, 60));
        Assert.True(g.Engaged);
    }

    [Fact]
    public void Guard_engages_on_gpu_too()
    {
        var g = new SafetyGuardPolicy(95, 85);
        g.Next(60, 86);
        Assert.Equal(GuardAction.Engage, g.Next(60, 88));
    }

    [Fact]
    public void Guard_releases_only_ten_degrees_lower_twice()
    {
        var g = new SafetyGuardPolicy(95, 85);
        g.Next(96, 60);
        g.Next(96, 60);
        Assert.Equal(GuardAction.None, g.Next(90, 60));  // below 95 but not 85
        Assert.Equal(GuardAction.None, g.Next(85, 60));
        Assert.Equal(GuardAction.Release, g.Next(84, 70));
        Assert.False(g.Engaged);
    }

    [Fact]
    public void Guard_never_releases_without_readings()
    {
        var g = new SafetyGuardPolicy(95, 85);
        g.Next(99, null);
        g.Next(99, null);
        Assert.Equal(GuardAction.None, g.Next(null, null));
        Assert.Equal(GuardAction.None, g.Next(null, null));
        Assert.True(g.Engaged);
    }

    // ------------------------------------------------------------------ probe verdicts

    [Theory]
    [InlineData(1700, 3200, 3200, 3200, "kept")]
    [InlineData(1700, 3200, 1700, 3200, "reverted")]
    [InlineData(1700, 1750, 1700, 3200, "ignored")]
    [InlineData(1700, 1900, 3100, 3200, "kept")]        // slow ramp
    [InlineData(3000, 3200, 3200, 3200, "inconclusive")] // fans were already fast
    public void Native_override_verdicts(int baseline, int after, int later, int target, string verdict) =>
        Assert.Equal(verdict, ProbeVerdicts.NativeOverride(baseline, after, later, target));

    [Theory]
    [InlineData(1700, 0, 1700, "stops")]
    [InlineData(1700, 1700, 1700, "clamped")]
    [InlineData(1700, 2600, 1700, "unclear")]
    public void Fan_zero_verdicts(int before, int after, int level1, string verdict) =>
        Assert.Equal(verdict, ProbeVerdicts.FanZero(before, after, level1));

    private static IEnumerable<FanStartSample> Off(int count, int cpu, int? pch) => Enumerable.Repeat(new FanStartSample(cpu, pch, false), count);

    [Fact]
    public void Fan_start_with_a_cold_chipset_is_the_cpu() =>
        Assert.Equal("CPU", FanStartVerdict.Decide([.. Off(4, 47, 34), new(48, 35, true)], 37, 65));

    [Fact]
    public void Fan_start_is_the_chipset_only_if_a_warm_cpu_alone_did_not_start_them()
    {
        Assert.Equal("chipset", FanStartVerdict.Decide([.. Off(5, 50, 35), .. Off(20, 50, 37), new(50, 38, true)], 37, 65));
        // Both warmed up together, as in the log of 2026-12-22: proves nothing.
        Assert.Equal("unclear", FanStartVerdict.Decide([.. Off(9, 44, 36), new(47, 38, true)], 37, 65));
        // Warm and cold, but not long enough in a row.
        Assert.Equal("unclear", FanStartVerdict.Decide([.. Off(4, 50, 35), .. Off(1, 45, 35), .. Off(4, 50, 35), new(50, 38, true)], 37, 65));
    }

    [Fact]
    public void Fan_start_near_the_cpu_threshold_or_without_a_chipset_reading_is_unclear()
    {
        Assert.Equal("unclear", FanStartVerdict.Decide([.. Off(6, 50, 35), new(64, 35, true)], 37, 65));
        Assert.Equal("unclear", FanStartVerdict.Decide([.. Off(6, 50, 35), new(50, null, true)], 37, 65));
        Assert.Equal("no start", FanStartVerdict.Decide([.. Off(200, 50, 39)], 37, 65));
        Assert.Equal("no start", FanStartVerdict.Decide([], 37, 65));
    }

    [Fact]
    public void Fan_log_says_whose_curve_is_active()
    {
        var none = new Dictionary<PowerLimit, int>();
        var native = new ApplyPlan(PerformanceMode.Silent, PowerModeState.Quiet, FanCurve.Default, none, false);
        Assert.StartsWith("FIRMWARE'S OWN CURVE", FanControlService.DescribeCurveOwner(native, nativeKept: false));
        Assert.StartsWith("our curve", FanControlService.DescribeCurveOwner(native, nativeKept: true));
        Assert.StartsWith("our curve", FanControlService.DescribeCurveOwner(native with { FirmwareMode = PowerModeState.GodMode }, nativeKept: false));
        Assert.Equal("no custom curve", FanControlService.DescribeCurveOwner(null, false));
    }

    [Theory]
    [InlineData(1700, 3200, 1700, 3200, "both fans")]
    [InlineData(1700, 3200, 1700, 1700, "CPU fan only")]
    [InlineData(1700, 1700, 1700, 3200, "GPU fan only")]
    [InlineData(1700, 1800, 1700, 1700, "no effect")]
    public void Fsid_verdicts(int cpuB, int cpuA, int gpuB, int gpuA, string verdict) =>
        Assert.Equal(verdict, ProbeVerdicts.FsidTarget(cpuB, cpuA, gpuB, gpuA));
}
