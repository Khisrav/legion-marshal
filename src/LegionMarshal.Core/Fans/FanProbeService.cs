using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;

namespace LegionMarshal.Core.Fans;

public enum ProbeKind
{
    /// <summary>A: does the firmware keep our fan table in its own modes (Quiet/Balance/Performance)?</summary>
    NativeOverride,
    /// <summary>Does fan level 0 stop the fans, get clamped, or get rejected?</summary>
    FanZero,
    /// <summary>Do FSID 1 / 2 address the CPU and GPU fan separately?</summary>
    Fsid,
    /// <summary>In Custom with level 0 at idle: does the CPU or the chipset (PCH) sensor start the fans?</summary>
    FanStart,
}

public sealed record ProbeResult(ProbeKind Kind, string Verdict, string Details);

/// <summary>Pure verdicts from RPM samples. Unit-tested.</summary>
public static class ProbeVerdicts
{
    /// <summary>Fans count as "raised" when they run at least this much faster than before the write.</summary>
    public const int RpmMargin = 500;

    public static string NativeOverride(int baseline, int afterWrite, int later, int targetRpm)
    {
        if (baseline >= targetRpm - RpmMargin) return "inconclusive";
        var raised = afterWrite >= baseline + RpmMargin;
        var held = later >= baseline + RpmMargin;
        return (raised, held) switch
        {
            (true, true) => "kept",
            (true, false) => "reverted",
            (false, true) => "kept",   // slow ramp: higher later
            _ => "ignored",
        };
    }

    public static string FanZero(int before, int after, int level1Rpm)
    {
        if (after < 300) return "stops";
        if (after <= Math.Max(level1Rpm, before) + 300) return "clamped";
        return "unclear";
    }

    public static string FsidTarget(int cpuBefore, int cpuAfter, int gpuBefore, int gpuAfter)
    {
        var cpu = cpuAfter >= cpuBefore + RpmMargin;
        var gpu = gpuAfter >= gpuBefore + RpmMargin;
        return (cpu, gpu) switch
        {
            (true, true) => "both fans",
            (true, false) => "CPU fan only",
            (false, true) => "GPU fan only",
            _ => "no effect",
        };
    }
}

/// <summary>
/// The Phase 2 probes (PLAN.md section 5). Each one is started by the user, writes only fan tables (plus nothing
/// else), checks temperatures first, and always puts the previous table back in a finally block. Results go to the
/// log ("PROBE ..."), config (probe_* keys) and the diagnostics report.
/// </summary>
public sealed class FanProbeService(FanControlService fans, SensorService sensors)
{
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(10);
    private const int MaxStartTemp = 70;

    public static string? LastResult(ProbeKind kind) => AppConfig.GetString(Key(kind));

    public async Task<ProbeResult> RunAsync(ProbeKind kind, IProgress<string>? progress = null)
    {
        Logger.WriteLine($"PROBE {kind}: start (user clicked)");
        ProbeResult result;
        try
        {
            result = kind switch
            {
                ProbeKind.NativeOverride => await NativeOverrideAsync(progress).ConfigureAwait(false),
                ProbeKind.FanZero => await FanZeroAsync(progress).ConfigureAwait(false),
                ProbeKind.Fsid => await FsidAsync(progress).ConfigureAwait(false),
                ProbeKind.FanStart => await FanStartAsync(progress).ConfigureAwait(false),
                _ => throw new ArgumentOutOfRangeException(nameof(kind)),
            };
        }
        catch (Exception ex)
        {
            result = new ProbeResult(kind, "error", $"{ex.GetType().Name}: {ex.Message}");
        }

        Logger.WriteLine($"PROBE {kind}: {result.Verdict} | {result.Details}");
        if (result.Verdict is not ("error" or "not run" or "aborted")) AppConfig.Set(Key(kind), result.Verdict);
        return result;
    }

    private static string Key(ProbeKind kind) => kind switch
    {
        ProbeKind.NativeOverride => ProbeKeys.NativeOverride,
        ProbeKind.FanZero => ProbeKeys.FanZero,
        ProbeKind.FanStart => ProbeKeys.FanStart,
        _ => ProbeKeys.Fsid,
    };

    /// <summary>
    /// Probe A, higher curve only: in a firmware mode, write a table that is never below the default but asks for
    /// level 6 at idle. If the fans speed up and stay up, the firmware keeps our table in its own modes.
    /// </summary>
    private async Task<ProbeResult> NativeOverrideAsync(IProgress<string>? progress)
    {
        var mode = await fans.ReadFirmwareModeAsync().ConfigureAwait(false);
        if (mode is not (PowerModeState.Quiet or PowerModeState.Balance or PowerModeState.Performance))
            return new ProbeResult(ProbeKind.NativeOverride, "not run", $"Select Silent, Balanced or Turbo first (now: {mode?.ToString() ?? "unknown"}).");

        var (ok, reason, before) = await PreconditionAsync().ConfigureAwait(false);
        if (!ok) return new ProbeResult(ProbeKind.NativeOverride, "not run", reason);

        var fanList = await fans.GetFansAsync().ConfigureAwait(false);
        var target = fanList.FirstOrDefault()?.RpmFor(6) ?? 3200;
        var baseline = Max(before);

        try
        {
            progress?.Report("Writing a higher fan table in the firmware mode...");
            if (await fans.WriteFanTableAsync(FanCurve.HigherOnly(6), "probe.native_override") is null)
                return new ProbeResult(ProbeKind.NativeOverride, "rejected", "Fan_Set_Table failed in firmware mode " + mode);

            progress?.Report("Waiting 10 s for the fans...");
            await Task.Delay(Settle).ConfigureAwait(false);
            var after = Max(await SampleAsync().ConfigureAwait(false));
            progress?.Report("Waiting another 20 s: does the firmware keep it?");
            await Task.Delay(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            var later = Max(await SampleAsync().ConfigureAwait(false));

            var verdict = ProbeVerdicts.NativeOverride(baseline, after, later, target);
            return new ProbeResult(ProbeKind.NativeOverride, verdict,
                $"mode {mode}, fan RPM before {baseline}, after 10 s {after}, after 30 s {later}, level-6 RPM {target}");
        }
        finally
        {
            progress?.Report("Restoring the default fan table...");
            await fans.WriteFanTableAsync(FanCurve.Default, "probe.restore").ConfigureAwait(false);
        }
    }

    /// <summary>Level 0 at idle temperatures, in Custom only, aborted if anything warms up.</summary>
    private async Task<ProbeResult> FanZeroAsync(IProgress<string>? progress)
    {
        var mode = await fans.ReadFirmwareModeAsync().ConfigureAwait(false);
        if (mode != PowerModeState.GodMode)
            return new ProbeResult(ProbeKind.FanZero, "not run", $"Select Custom first (now: {mode?.ToString() ?? "unknown"}).");

        var (ok, reason, before) = await PreconditionAsync(maxTemp: 60).ConfigureAwait(false);
        if (!ok) return new ProbeResult(ProbeKind.FanZero, "not run", reason);

        var level1 = (await fans.GetFansAsync().ConfigureAwait(false)).FirstOrDefault()?.RpmFor(1) ?? 1700;
        var restore = fans.Applied?.FanTable ?? FanCurve.Default;
        try
        {
            progress?.Report("Writing level 0 for the idle steps...");
            if (await fans.WriteFanTableAsync([0, 0, 0, 0, 0, 6, 7, 8, 9, 10], "probe.fan_zero") is null)
                return new ProbeResult(ProbeKind.FanZero, "rejected", "Fan_Set_Table refused a table with level 0");

            // The EC may wait a while before it stops a fan, and each fan counts on its own (the first run watched
            // 16 s and took the faster fan, which said "clamped" although level 0 does stop the fans).
            int lowestCpu = int.MaxValue, lowestGpu = int.MaxValue;
            const int seconds = 40;
            for (var t = 2; t <= seconds; t += 2)
            {
                progress?.Report($"Watching the fans ({t}/{seconds} s)...");
                await Task.Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                var r = await ReadAsync().ConfigureAwait(false);
                if (r.CpuTempC >= MaxStartTemp || r.GpuTempC >= MaxStartTemp || r.PchTempC >= MaxStartTemp)
                    return new ProbeResult(ProbeKind.FanZero, "aborted", $"temperature rose to CPU {r.CpuTempC} / GPU {r.GpuTempC} / PCH {r.PchTempC} C");
                if (r.CpuFanRpm is { } c) lowestCpu = Math.Min(lowestCpu, c);
                if (r.GpuFanRpm is { } g) lowestGpu = Math.Min(lowestGpu, g);
            }

            var cpu = ProbeVerdicts.FanZero(before.CpuFanRpm ?? 0, lowestCpu, level1);
            var gpu = ProbeVerdicts.FanZero(before.GpuFanRpm ?? 0, lowestGpu, level1);
            var verdict = cpu == gpu ? cpu : $"CPU fan {cpu}, GPU fan {gpu}";
            return new ProbeResult(ProbeKind.FanZero, verdict,
                $"CPU fan {before.CpuFanRpm} -> lowest {lowestCpu} RPM, GPU fan {before.GpuFanRpm} -> lowest {lowestGpu} RPM " +
                $"over {seconds} s; temps at start CPU {before.CpuTempC} / GPU {before.GpuTempC} / PCH {before.PchTempC} C; level-1 RPM {level1}");
        }
        finally
        {
            progress?.Report("Restoring the fan table...");
            await fans.WriteFanTableAsync(restore, "probe.restore").ConfigureAwait(false);
        }
    }

    /// <summary>F3 says FSID 0 drives both fans. Try FSID 1 and 2 with the higher-only table and see which fan reacts.</summary>
    private async Task<ProbeResult> FsidAsync(IProgress<string>? progress)
    {
        var (ok, reason, _) = await PreconditionAsync().ConfigureAwait(false);
        if (!ok) return new ProbeResult(ProbeKind.Fsid, "not run", reason);

        var restore = fans.Applied?.FanTable ?? FanCurve.Default;
        var details = new List<string>();
        var verdicts = new List<string>();
        try
        {
            foreach (byte fsid in new byte[] { 1, 2 })
            {
                progress?.Report($"Restoring, then trying FSID {fsid}...");
                await fans.WriteFanTableAsync(restore, "probe.restore").ConfigureAwait(false);
                await Task.Delay(Settle).ConfigureAwait(false);
                var b = await ReadAsync().ConfigureAwait(false);

                if (await fans.WriteFanTableAsync(FanCurve.HigherOnly(6), $"probe.fsid{fsid}", fsid) is null)
                {
                    verdicts.Add($"FSID {fsid}: rejected");
                    continue;
                }
                await Task.Delay(Settle).ConfigureAwait(false);
                var a = await ReadAsync().ConfigureAwait(false);
                var v = ProbeVerdicts.FsidTarget(b.CpuFanRpm ?? 0, a.CpuFanRpm ?? 0, b.GpuFanRpm ?? 0, a.GpuFanRpm ?? 0);
                verdicts.Add($"FSID {fsid}: {v}");
                details.Add($"FSID {fsid}: CPU fan {b.CpuFanRpm}->{a.CpuFanRpm}, GPU fan {b.GpuFanRpm}->{a.GpuFanRpm}");
            }
        }
        finally
        {
            progress?.Report("Restoring the fan table (FSID 0)...");
            await fans.WriteFanTableAsync(restore, "probe.restore").ConfigureAwait(false);
        }

        return new ProbeResult(ProbeKind.Fsid, string.Join("; ", verdicts), string.Join("; ", details));
    }

    /// <summary>
    /// Fans off, then a light CPU load that keeps the CPU warm but below its own first threshold. With a cold chipset
    /// that shows whether the CPU alone starts the fans; the load goes on until the chipset has warmed up as well.
    /// </summary>
    private async Task<ProbeResult> FanStartAsync(IProgress<string>? progress)
    {
        const ProbeKind kind = ProbeKind.FanStart;
        const int sampleSeconds = 2, stopSeconds = 180, watchSeconds = 420;

        // Custom or a virtual profile: anywhere else the firmware ignores the table and runs its own curve.
        var mode = await fans.ReadFirmwareModeAsync().ConfigureAwait(false);
        if (mode != PowerModeState.GodMode)
            return new ProbeResult(kind, "not run", $"The firmware must be in Custom (now: {mode?.ToString() ?? "unknown"}). Select Custom, or untick \"Use native mode\" for this mode and apply its fan curve.");

        var (ok, reason, first) = await PreconditionAsync(maxTemp: 60).ConfigureAwait(false);
        if (!ok) return new ProbeResult(kind, "not run", reason);
        if (first.PchTempC is null) return new ProbeResult(kind, "not run", "This model reports no chipset temperature.");

        var cpuFan = (await fans.GetFansAsync().ConfigureAwait(false)).FirstOrDefault(f => f.FanId == 1);
        var pchStep = cpuFan?.Sensors.FirstOrDefault(s => s.SensorId == 1)?.Temps[0];
        var cpuStep = cpuFan?.Sensors.FirstOrDefault(s => s.SensorId == 4)?.Temps[0];
        if (pchStep is not { } pchLimit || cpuStep is not { } cpuLimit)
            return new ProbeResult(kind, "not run", "This model's fan table has no separate CPU and chipset thresholds.");

        // Warm enough to match the starts seen in the log (46-47 C), well below the CPU's own first threshold.
        int warm = Math.Min(50, cpuLimit - 12), tooWarm = cpuLimit - 7;

        var restore = fans.Applied?.FanTable ?? FanCurve.Default;
        var samples = new List<FanStartSample>();
        using var load = new LightCpuLoad();
        try
        {
            progress?.Report("Writing level 0 for the idle steps...");
            if (await fans.WriteFanTableAsync([0, 0, 0, 0, 0, 6, 7, 8, 9, 10], "probe.fan_start") is null)
                return new ProbeResult(kind, "rejected", "Fan_Set_Table refused a table with level 0");

            // Part 1: the fans must be off and the chipset cold, otherwise nothing can be told apart.
            var ready = false;
            for (var t = sampleSeconds; t <= stopSeconds && !ready; t += sampleSeconds)
            {
                await Task.Delay(TimeSpan.FromSeconds(sampleSeconds)).ConfigureAwait(false);
                var r = await ReadAsync().ConfigureAwait(false);
                if (Hot(r)) return Aborted(r);
                ready = r.CpuFanRpm == 0 && r.GpuFanRpm is null or 0 && r.PchTempC < pchLimit - 1;
                progress?.Report($"Waiting for fans off and chipset below {pchLimit - 1} °C ({t}/{stopSeconds} s): {Show(r)}");
            }
            if (!ready)
                return new ProbeResult(kind, "not run", $"The fans didn't stop with the chipset below {pchLimit - 1} C within {stopSeconds} s. Let the laptop cool down and try again.");

            // Part 2: warm the CPU, hold it there, and wait for the fans.
            SensorReading last = first;
            for (var t = sampleSeconds; t <= watchSeconds; t += sampleSeconds)
            {
                await Task.Delay(TimeSpan.FromSeconds(sampleSeconds)).ConfigureAwait(false);
                var r = await ReadAsync().ConfigureAwait(false);
                if (Hot(r)) return Aborted(r);
                if (r.CpuTempC is not { } cpu || (r.CpuFanRpm is null && r.GpuFanRpm is null)) continue;
                last = r;
                samples.Add(new FanStartSample(cpu, r.PchTempC, Max(r) > 0));
                Logger.WriteLine($"PROBE {kind}: t={t}s load={load.Percent}% {Show(r)}");
                if (Max(r) > 0) break;

                load.Percent += cpu >= tooWarm ? -15 : cpu < warm ? 4 : cpu > warm + 4 ? -4 : 0;
                progress?.Report($"Watching ({t}/{watchSeconds} s): {Show(r)}");
            }

            if (await fans.ReadFirmwareModeAsync().ConfigureAwait(false) != PowerModeState.GodMode)
                return new ProbeResult(kind, "aborted", "The performance mode changed during the probe.");

            var verdict = FanStartVerdict.Decide(samples, pchLimit, cpuLimit);
            var coldMax = samples.Where(s => !s.Running && s.Pch < pchLimit).Select(s => s.Cpu).DefaultIfEmpty(0).Max();
            return new ProbeResult(kind, verdict,
                $"after {samples.Count * sampleSeconds} s: {Show(last)}; warmest CPU with fans off and chipset below {pchLimit} C: {coldMax} C; " +
                $"thresholds: chipset {pchLimit} C, CPU {cpuLimit} C");
        }
        finally
        {
            load.Percent = 0;
            progress?.Report("Restoring the fan table...");
            await fans.WriteFanTableAsync(restore, "probe.restore").ConfigureAwait(false);
        }

        bool Hot(SensorReading r) => fans.GuardEngaged || r.CpuTempC >= MaxStartTemp || r.GpuTempC >= MaxStartTemp || r.PchTempC >= MaxStartTemp;
        static ProbeResult Aborted(SensorReading r) => new(kind, "aborted", "Too warm: " + Show(r));
        static string Show(SensorReading r) => $"CPU {r.CpuTempC} C, chipset {r.PchTempC} C, fans {r.CpuFanRpm}/{r.GpuFanRpm} RPM";
    }

    private async Task<(bool ok, string reason, SensorReading reading)> PreconditionAsync(int maxTemp = MaxStartTemp)
    {
        var r = await ReadAsync().ConfigureAwait(false);
        if (r.CpuTempC is null || r.CpuFanRpm is null)
            return (false, "No sensor readings (is the app elevated?).", r);
        if (r.CpuTempC >= maxTemp || r.GpuTempC >= maxTemp)
            return (false, $"Too warm to probe (CPU {r.CpuTempC} C, GPU {r.GpuTempC} C; needs below {maxTemp} C). Let the laptop idle.", r);
        if (fans.GuardEngaged)
            return (false, "The fan safety guard is engaged.", r);
        return (true, "", r);
    }

    private async Task<SensorReading> SampleAsync()
    {
        // Three readings 1 s apart; the highest fan speed counts (RPM readings jitter).
        SensorReading best = SensorReading.Empty;
        for (var i = 0; i < 3; i++)
        {
            var r = await ReadAsync().ConfigureAwait(false);
            if (Max(r) >= Max(best)) best = r;
            await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }
        return best;
    }

    private async Task<SensorReading> ReadAsync()
    {
        for (var i = 0; i < 5; i++)
        {
            var r = await sensors.ReadAsync().ConfigureAwait(false);
            if (!ReferenceEquals(r, SensorReading.Empty)) return r;
            await Task.Delay(200).ConfigureAwait(false);
        }
        return SensorReading.Empty;
    }

    private static int Max(SensorReading r) => Math.Max(r.CpuFanRpm ?? 0, r.GpuFanRpm ?? 0);
}
