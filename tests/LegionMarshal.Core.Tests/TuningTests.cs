using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LegionMarshal.Core.Tuning;
using Xunit;

namespace LegionMarshal.Core.Tests;

/// <summary>Phase 3 pure logic: OC mailbox encoding, mailbox client, probe verdict, undervolt safety, GPU ranges.</summary>
public sealed class TuningTests
{
    // ------------------------------------------------------------------ OC mailbox encoding

    [Fact]
    public void Write_command_matches_known_intel_undervolt_values()
    {
        // intel-undervolt / undervolt.py: -100 mV on the core plane = 0x80000011F3400000.
        Assert.Equal(0x80000011F3400000UL, IntelOcMailbox.EncodeWrite(VoltagePlane.Core, -100));
        // -50 mV: round(-51.2) = -51 units -> 0xF9A00000; cache plane = 2 in bits 42:40.
        Assert.Equal(0x80000011F9A00000UL, IntelOcMailbox.EncodeWrite(VoltagePlane.Core, -50));
        Assert.Equal(0x80000211F9A00000UL, IntelOcMailbox.EncodeWrite(VoltagePlane.Cache, -50));
        Assert.Equal(0x8000001100000000UL, IntelOcMailbox.EncodeWrite(VoltagePlane.Core, 0));
    }

    [Fact]
    public void Read_command_has_busy_bit_plane_and_read_opcode()
    {
        Assert.Equal(0x8000001000000000UL, IntelOcMailbox.EncodeRead(VoltagePlane.Core));
        Assert.Equal(0x8000021000000000UL, IntelOcMailbox.EncodeRead(VoltagePlane.Cache));
    }

    [Fact]
    public void Every_offset_from_0_to_minus_150_round_trips()
    {
        for (var mv = 0; mv >= UndervoltLimits.Min; mv--)
        {
            var encoded = IntelOcMailbox.EncodeWrite(VoltagePlane.Core, mv);
            Assert.Equal(mv, IntelOcMailbox.DecodeOffsetMillivolts(encoded));
            Assert.Equal(VoltagePlane.Core, IntelOcMailbox.DecodePlane(encoded));
        }
    }

    [Fact]
    public void Units_are_eleven_bit_signed_and_clamped()
    {
        Assert.Equal(-10, IntelOcMailbox.ToUnits(-10));
        Assert.Equal(-154, IntelOcMailbox.ToUnits(-150));
        Assert.Equal(-1024, IntelOcMailbox.ToUnits(-5000));
        Assert.Equal(1023, IntelOcMailbox.ToUnits(5000));
        Assert.Equal(25, IntelOcMailbox.DecodeOffsetMillivolts(IntelOcMailbox.EncodeWrite(VoltagePlane.Core, 25)));
    }

    [Fact]
    public void Status_busy_and_vid_decode()
    {
        Assert.True(IntelOcMailbox.IsBusy(IntelOcMailbox.EncodeRead(VoltagePlane.Core)));
        Assert.False(IntelOcMailbox.IsBusy(0x00000000F9A00000UL));
        Assert.Equal(0, IntelOcMailbox.DecodeStatus(0x00000000F9A00000UL));
        Assert.Equal(1, IntelOcMailbox.DecodeStatus(0x0000000100000000UL));
        Assert.Equal("OC locked", IntelOcMailbox.StatusName(1));
        // 0x198 bits 47:32 = 8192 -> 1.000 V
        Assert.Equal(1000.0, IntelOcMailbox.DecodeVidMillivolts(0x0000200000000000UL), 3);
    }

    // ------------------------------------------------------------------ mailbox client + probe verdict

    /// <summary>Emulates MSR 0x150: offsets per plane, or a locked part (status 1), or one that accepts and ignores writes.</summary>
    private sealed class FakeMailbox(FakeMailbox.Behaviour behaviour = FakeMailbox.Behaviour.Normal) : IMsrAccess
    {
        public enum Behaviour { Normal, Locked, IgnoresWrites, Denied }

        public readonly Dictionary<VoltagePlane, int> Offsets = new();
        private ulong _register;

        public bool TryWrite(uint msr, ulong value)
        {
            if (behaviour == Behaviour.Denied || msr != IntelOcMailbox.MailboxMsr) return false;
            var plane = IntelOcMailbox.DecodePlane(value);
            var command = (byte)(value >> 32);
            if (behaviour == Behaviour.Locked) { _register = 1UL << 32; return true; }
            if (command == IntelOcMailbox.WriteOffsetCommand && behaviour == Behaviour.Normal)
                Offsets[plane] = IntelOcMailbox.DecodeOffsetMillivolts(value);
            var current = Offsets.GetValueOrDefault(plane);
            _register = (ulong)(IntelOcMailbox.ToUnits(current) & 0x7FF) << 21; // completed: busy clear, status 0
            return true;
        }

        public bool TryRead(uint msr, out ulong value)
        {
            value = _register;
            return behaviour != Behaviour.Denied && msr == IntelOcMailbox.MailboxMsr;
        }
    }

    [Fact]
    public void Client_writes_and_reads_back_per_plane()
    {
        var fake = new FakeMailbox();
        var client = new OcMailboxClient(fake);
        Assert.True(client.WriteOffset(VoltagePlane.Core, -40).Ok);
        Assert.True(client.WriteOffset(VoltagePlane.Cache, -30).Ok);
        Assert.Equal(-40, client.ReadOffset(VoltagePlane.Core).OffsetMv);
        Assert.Equal(-30, client.ReadOffset(VoltagePlane.Cache).OffsetMv);
        Assert.Equal(0, client.ReadOffset(VoltagePlane.SystemAgent).OffsetMv);
    }

    [Fact]
    public void Client_reports_locked_status_and_driver_refusal()
    {
        var locked = new OcMailboxClient(new FakeMailbox(FakeMailbox.Behaviour.Locked)).WriteOffset(VoltagePlane.Core, -10);
        Assert.False(locked.Ok);
        Assert.Equal(1, locked.Status);

        var denied = new OcMailboxClient(new FakeMailbox(FakeMailbox.Behaviour.Denied)).ReadOffset(VoltagePlane.Core);
        Assert.False(denied.Ok);
        Assert.NotNull(denied.Error);
    }

    private static string ProbeOn(FakeMailbox fake)
    {
        var client = new OcMailboxClient(fake);
        var wc = client.WriteOffset(VoltagePlane.Core, -10);
        var wk = client.WriteOffset(VoltagePlane.Cache, -10);
        return UndervoltProbeVerdict.From(wc, client.ReadOffset(VoltagePlane.Core), wk, client.ReadOffset(VoltagePlane.Cache));
    }

    [Fact]
    public void Probe_verdicts()
    {
        Assert.Equal("unlocked", ProbeOn(new FakeMailbox()));
        Assert.Equal("locked", ProbeOn(new FakeMailbox(FakeMailbox.Behaviour.Locked)));
        Assert.Equal("locked", ProbeOn(new FakeMailbox(FakeMailbox.Behaviour.IgnoresWrites)));
        Assert.Equal("inconclusive", ProbeOn(new FakeMailbox(FakeMailbox.Behaviour.Denied)));
    }

    // ------------------------------------------------------------------ undervolt values + safety

    [Fact]
    public void Values_clamp_and_round_trip_through_config_text()
    {
        Assert.Equal(new UndervoltValues(-150, 0), new UndervoltValues(-400, 25).Clamped());
        var v = new UndervoltValues(-55, -40);
        Assert.Equal(v, UndervoltValues.Parse(v.Format()));
        Assert.Null(UndervoltValues.Parse("abc"));
        Assert.Null(UndervoltValues.Parse("-5"));
        Assert.True(UndervoltValues.Stock.IsStock);
    }

    [Fact]
    public void Trial_is_needed_only_for_new_non_stock_values()
    {
        var confirmed = new UndervoltValues(-40, -40);
        Assert.False(UndervoltSafety.NeedsTrial(UndervoltValues.Stock, confirmed));
        Assert.False(UndervoltSafety.NeedsTrial(UndervoltValues.Stock, null));
        Assert.False(UndervoltSafety.NeedsTrial(new UndervoltValues(-40, -40), confirmed));
        Assert.True(UndervoltSafety.NeedsTrial(new UndervoltValues(-50, -40), confirmed));
        Assert.True(UndervoltSafety.NeedsTrial(new UndervoltValues(-10, -10), null));
    }

    [Fact]
    public void Trial_survives_after_30_seconds()
    {
        var start = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);
        var trial = new UndervoltTrial(PerformanceMode.Turbo, new UndervoltValues(-50, -50), start);
        Assert.False(UndervoltSafety.HasSurvived(trial, start.AddSeconds(29.9)));
        Assert.True(UndervoltSafety.HasSurvived(trial, start.AddSeconds(30)));
    }

    [Fact]
    public void Crash_flag_at_start_means_recovery_to_confirmed_or_stock()
    {
        Assert.Equal(UndervoltStartup.Normal, UndervoltSafety.OnStartup(null));
        var flag = new UndervoltTrial(PerformanceMode.Turbo, new UndervoltValues(-80, -80), DateTime.UtcNow);
        Assert.Equal(UndervoltStartup.CrashRecovery, UndervoltSafety.OnStartup(flag));

        var withConfirmed = new UndervoltProfile(PerformanceMode.Turbo, new UndervoltValues(-80, -80), true, new UndervoltValues(-50, -50));
        Assert.Equal(new UndervoltValues(-50, -50), UndervoltSafety.AfterCrash(withConfirmed));
        var without = withConfirmed with { Confirmed = null };
        Assert.Equal(UndervoltValues.Stock, UndervoltSafety.AfterCrash(without));
    }

    [Fact]
    public void Trial_serializes_and_rejects_garbage()
    {
        var trial = new UndervoltTrial(PerformanceMode.Silent, new UndervoltValues(-20, -15), new DateTime(2026, 12, 12, 9, 30, 0, DateTimeKind.Utc));
        Assert.Equal(trial, UndervoltTrial.Parse(trial.Serialize()));
        Assert.Null(UndervoltTrial.Parse("nonsense"));
        Assert.Null(UndervoltTrial.Parse(null));
    }

    [Fact]
    public void Crash_flag_file_write_read_clear_and_corrupt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lm-uv-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new CrashFlagStore(Path.Combine(dir, "undervolt-trial.txt"));
            Assert.Null(store.Read());
            var trial = new UndervoltTrial(PerformanceMode.Turbo, new UndervoltValues(-60, -60), new DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc));
            store.Write(trial);
            Assert.Equal(trial, store.Read());
            store.Clear();
            Assert.Null(store.Read());

            // A damaged flag still counts as a crash (conservative).
            File.WriteAllText(store.FilePath, "garbage");
            Assert.Equal(UndervoltStartup.CrashRecovery, UndervoltSafety.OnStartup(store.Read()));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void Profile_target_is_stock_unless_apply_is_ticked()
    {
        var p = new UndervoltProfile(PerformanceMode.Balanced, new UndervoltValues(-30, -30), false, null);
        Assert.Equal(UndervoltValues.Stock, p.Target);
        Assert.Equal(new UndervoltValues(-30, -30), (p with { Apply = true }).Target);
    }

    [Fact]
    public void Read_back_within_one_millivolt_matches()
    {
        Assert.True(UndervoltSafety.Matches(-50, -50));
        Assert.True(UndervoltSafety.Matches(-50, -49));
        Assert.False(UndervoltSafety.Matches(-50, 0));
    }

    [Fact]
    public void Cpu_vendor_parsing()
    {
        Assert.Equal(CpuVendor.Intel, CpuInfo.ParseVendor("GenuineIntel"));
        Assert.Equal(CpuVendor.Amd, CpuInfo.ParseVendor("AuthenticAMD"));
        Assert.Equal(CpuVendor.Other, CpuInfo.ParseVendor("HygonGenuine"));
        Assert.False(AmdCurveOptimizer.IsAvailable);
    }

    // ------------------------------------------------------------------ GPU ranges

    [Fact]
    public void Driver_range_is_capped_like_g_helper()
    {
        // RTX 5070 Laptop (2026-12-11 diagnostics): P0 core -1000..+1000 MHz, memory -1000..+3000 MHz (in kHz from NVAPI).
        Assert.Equal(new ClockRange(-250, 250), GpuTuning.Effective(-1_000_000, 1_000_000, true, new ClockRange(-250, 250)));
        Assert.Equal(new ClockRange(-500, 500), GpuTuning.Effective(-1_000_000, 3_000_000, true, new ClockRange(-500, 500)));
        Assert.Equal(new ClockRange(-100, 200), GpuTuning.Effective(-100_000, 200_000, true, new ClockRange(-250, 250)));
    }

    [Fact]
    public void Non_editable_or_empty_driver_ranges_are_not_offered()
    {
        Assert.False(GpuTuning.Effective(-1_000_000, 1_000_000, false, new ClockRange(-250, 250)).IsAdjustable);
        Assert.False(GpuTuning.Effective(0, 0, true, new ClockRange(-250, 250)).IsAdjustable);
        // Stock (0) always stays reachable.
        Assert.Equal(new ClockRange(0, 250), GpuTuning.Effective(100_000, 900_000, true, new ClockRange(-250, 250)));
    }

    [Fact]
    public void Offsets_round_to_5_mhz_and_clamp()
    {
        var range = new ClockRange(-250, 250);
        Assert.Equal(105, GpuTuning.NormalizeOffset(103, range));
        Assert.Equal(250, GpuTuning.NormalizeOffset(400, range));
        Assert.Equal(-250, GpuTuning.NormalizeOffset(-999, range));
        Assert.Equal(0, GpuTuning.NormalizeOffset(120, ClockRange.None));
    }

    [Fact]
    public void Clock_limit_zero_or_3000_means_default()
    {
        Assert.Equal(0, GpuTuning.NormalizeMaxClock(0));
        Assert.Equal(0, GpuTuning.NormalizeMaxClock(3000));
        Assert.Equal(0, GpuTuning.NormalizeMaxClock(4000));
        Assert.Equal(1235, GpuTuning.NormalizeMaxClock(1234));
        Assert.Equal(400, GpuTuning.NormalizeMaxClock(100));
        Assert.Equal(2995, GpuTuning.NormalizeMaxClock(2999));
    }

    [Fact]
    public void Gpu_read_back_and_stock()
    {
        var target = new GpuClocks(100, 300, 0);
        Assert.True(GpuTuning.OffsetsMatch(target, 100, 300));
        Assert.False(GpuTuning.OffsetsMatch(target, 0, 300));
        Assert.True(GpuClocks.Stock.IsStock);
        Assert.Equal(GpuClocks.Stock, new GpuProfile(PerformanceMode.Turbo, target, false).Target);
        Assert.Equal(target, new GpuProfile(PerformanceMode.Turbo, target, true).Target);
    }
}

/// <summary>Phase 3 per-mode plans stored in config.json (AppConfig is static: one at a time).</summary>
[Collection("static-state")]
public sealed class TuningProfileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lm-tests-" + Guid.NewGuid().ToString("N"));

    public TuningProfileTests()
    {
        Directory.CreateDirectory(_dir);
        Logger.SetLogFile(Path.Combine(_dir, "log.txt"));
        AppConfig.Load(Path.Combine(_dir, "config.json"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* best effort */ }
    }

    [Fact]
    public void Undervolt_is_stored_per_mode()
    {
        UndervoltProfiles.SaveValues(PerformanceMode.Turbo, new UndervoltValues(-60, -55));
        UndervoltProfiles.SetApply(PerformanceMode.Turbo, true);
        UndervoltProfiles.SetConfirmed(PerformanceMode.Turbo, new UndervoltValues(-50, -50));

        var turbo = UndervoltProfiles.Load(PerformanceMode.Turbo);
        Assert.Equal(new UndervoltValues(-60, -55), turbo.Target);
        Assert.Equal(new UndervoltValues(-50, -50), turbo.Confirmed);
        Assert.Equal(-60, AppConfig.Get("uv_core_turbo"));

        var balanced = UndervoltProfiles.Load(PerformanceMode.Balanced);
        Assert.Equal(UndervoltValues.Stock, balanced.Target);
        Assert.False(balanced.Apply);
    }

    [Fact]
    public void Undervolt_values_out_of_range_are_clamped_on_load_and_reset_keeps_confirmed()
    {
        AppConfig.Set("uv_core_silent", -500);
        AppConfig.Set("uv_cache_silent", 30);
        Assert.Equal(new UndervoltValues(-150, 0), UndervoltProfiles.Load(PerformanceMode.Silent).Values);

        UndervoltProfiles.SetConfirmed(PerformanceMode.Silent, new UndervoltValues(-20, -20));
        UndervoltProfiles.SetApply(PerformanceMode.Silent, true);
        UndervoltProfiles.Reset(PerformanceMode.Silent);
        var p = UndervoltProfiles.Load(PerformanceMode.Silent);
        Assert.Equal(UndervoltValues.Stock, p.Values);
        Assert.False(p.Apply);
        Assert.Equal(new UndervoltValues(-20, -20), p.Confirmed); // what ran fine stays known
    }

    [Fact]
    public void Gpu_clocks_are_stored_per_mode_with_g_helper_keys()
    {
        GpuTuning.Save(PerformanceMode.Custom, new GpuClocks(150, 400, 2400));
        GpuTuning.SetApply(PerformanceMode.Custom, true);
        Assert.Equal(150, AppConfig.Get("gpu_core_custom"));
        Assert.Equal(2400, AppConfig.Get("gpu_clock_limit_custom"));

        var custom = GpuTuning.Load(PerformanceMode.Custom);
        Assert.Equal(new GpuClocks(150, 400, 2400), custom.Target);
        Assert.Equal(GpuClocks.Stock, GpuTuning.Load(PerformanceMode.Turbo).Target);

        GpuTuning.Reset(PerformanceMode.Custom);
        Assert.False(AppConfig.Exists("gpu_apply_custom"));
        Assert.Equal(GpuClocks.Stock, GpuTuning.Load(PerformanceMode.Custom).Clocks);
    }

    [Fact]
    public void Gpu_caps_follow_config_overrides()
    {
        Assert.Equal(new ClockRange(-250, 250), GpuTuning.CoreCap);
        AppConfig.Set("max_gpu_core", 400);
        Assert.Equal(new ClockRange(-250, 400), GpuTuning.CoreCap);
        var ranges = new GpuTuningRanges("RTX", new ClockRange(-250, 400), new ClockRange(-500, 500), new ClockRange(-1000, 1000), new ClockRange(-1000, 3000), true);
        Assert.Equal(new GpuClocks(400, -500, 0), GpuTuning.Normalize(new GpuClocks(999, -999, 3000), ranges));
    }
}
