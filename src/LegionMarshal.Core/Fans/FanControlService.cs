using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Controllers.GodMode;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.System.Management;

namespace LegionMarshal.Core.Fans;

/// <summary>Chart data for one fan: RPM per level 1..10 and the temperature of each step (null = unused, 127).</summary>
public sealed record FanInfo(string Name, int FanId, IReadOnlyList<int> Rpm, IReadOnlyList<FanSensor> Sensors)
{
    /// <summary>The main sensor (most steps in use): CPU for fan 1, GPU for fan 2.</summary>
    public FanSensor Primary => Sensors[0];

    public int SensorId => Primary.SensorId;

    public IReadOnlyList<int?> Temps => Primary.Temps;

    /// <summary>RPM for a level 0..10 (level 0 = 0 RPM).</summary>
    public int RpmFor(int level) => level <= 0 ? 0 : Rpm[Math.Clamp(level, 1, Rpm.Count) - 1];

    /// <summary>
    /// What reaches step <paramref name="index"/> (0-based): the firmware runs the fan at the highest step any of its
    /// sensors has reached, e.g. "CPU ≥ 65°C or PCH ≥ 44°C".
    /// </summary>
    public string StepTrigger(int index) => string.Join(" or ", Sensors
        .Where(s => s.Temps.ElementAtOrDefault(index) is not null)
        .Select(s => $"{s.Name} ≥ {s.Temps[index]}°C"));
}

/// <summary>One sensor that drives a fan, with its threshold per step (null = this sensor never reaches that step).</summary>
public sealed record FanSensor(int SensorId, IReadOnlyList<int?> Temps)
{
    /// <summary>
    /// Sensor names follow LLT's feature ids: PchCurrentTemperature 0x0501, CpuCurrentTemperature 0x0504,
    /// GpuCurrentTemperature 0x0505 (and the GPU fan's sensor is 5).
    /// </summary>
    public string Name => SensorId switch { 1 => "PCH", 4 => "CPU", 5 => "GPU", _ => $"Sensor {SensorId}" };
}

/// <summary>
/// Fan curves and power limits per performance mode (Phase 2). Executes <see cref="ApplyPlan"/>s for
/// <see cref="PowerModeService"/>, keeps LLT's God Mode store in step (LLT re-applies it on Custom, AC plug-in and
/// resume), writes fan tables through the public Fan_Set_Table WMI method (our own validation: 0..10, non-decreasing,
/// so 0 is allowed), and runs the always-on fan safety guard while a curve slower than the firmware's is active.
/// </summary>
public sealed class FanControlService
{
    private static readonly TimeSpan GuardInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ReapplyDelay = TimeSpan.FromSeconds(4);

    private readonly GodModeController _godMode;
    private readonly PowerModeFeature _powerMode;
    private readonly SensorService _sensors;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly object _guardLock = new();

    private IReadOnlyList<PowerLimitRange>? _ranges;
    private IReadOnlyList<FanInfo>? _fans;
    private ApplyPlan? _applied;
    private SafetyGuardPolicy _guard = NewGuard();
    private System.Threading.Timer? _guardTimer;
    private int _guardBusy;
    private SensorReading? _lastReading;
    private string _lastTableWrite = "none";
    private int _reassertSeq;

    /// <summary>Raised when the guard engages (true) or releases (false). Thread-pool thread.</summary>
    public event EventHandler<bool>? GuardChanged;

    public FanControlService(GodModeController godMode, PowerModeFeature powerMode, SensorService sensors, PowerSourceService power)
    {
        _godMode = godMode;
        _powerMode = powerMode;
        _sensors = sensors;
        // Resume is handled by PowerModeService.RestoreAfterResumeAsync, which can also select a lost Custom again.
        power.Changed += async (_, _) => await ReapplyAfterAsync("power source change");
    }

    /// <summary>The plan written last (null = nothing beyond the firmware mode).</summary>
    public ApplyPlan? Applied => _applied;

    public bool GuardEngaged => _guard.Engaged;

    public bool GuardWatching => _guardTimer is not null;

    /// <summary>Probe A result: "kept" means the firmware keeps a fan table in its own modes.</summary>
    public static bool ProbeNativeOk => AppConfig.GetString(ProbeKeys.NativeOverride) == "kept";

    // ------------------------------------------------------------------------------------------ data

    /// <summary>Adjustable limits with ranges and per-mode defaults. LENOVO_CAPABILITY_DATA_01 is readable without admin.</summary>
    public async Task<IReadOnlyList<PowerLimitRange>> GetRangesAsync()
    {
        if (_ranges is not null) return _ranges;
        var rows = await AsyncHelpers.TryAsync("CapabilityData01", async () =>
            (await WMI.LenovoCapabilityData01.ReadAsync().ConfigureAwait(false))
            .Select(r => new CapabilityRow((uint)r.Id, r.DefaultValue, r.Min, r.Max, r.Step)).ToList(), []).ConfigureAwait(false);
        var ranges = PowerLimits.Parse(rows);
        if (ranges.Count > 0) _ranges = ranges;
        return ranges;
    }

    /// <summary>CPU and GPU fan: RPM per level and step temperatures from LENOVO_FAN_TABLE_DATA (readable without admin).</summary>
    public async Task<IReadOnlyList<FanInfo>> GetFansAsync()
    {
        if (_fans is not null) return _fans;
        var data = await AsyncHelpers.TryAsync("FanTableData", async () => (await WMI.LenovoFanTableData.ReadAsync().ConfigureAwait(false)).ToList(), []).ConfigureAwait(false);
        var fans = BuildFans(data.Select(d => (d.mode, (int)d.fanId, (int)d.sensorId, d.fanTableData, d.sensorTableData)));
        if (fans.Count > 0) _fans = fans;
        return fans;
    }

    /// <summary>
    /// Every sensor that drives each fan, the one with the most steps in use first (fan 1: CPU sensor 4, then the
    /// PCH sensor 1 that reaches steps 1-4 at 37/41/44/47 °C). Pure, tested.
    /// </summary>
    public static IReadOnlyList<FanInfo> BuildFans(IEnumerable<(int Mode, int FanId, int SensorId, ushort[] Rpm, ushort[] Temps)> rows)
    {
        var list = rows.Where(r => r.Rpm.Length == 10 && r.Temps.Length == 10).ToList();
        if (list.Count == 0) return [];
        var mode = list.Any(r => r.Mode == 255) ? 255 : list[0].Mode;

        var result = new List<FanInfo>();
        foreach (var fanId in list.Where(r => r.Mode == mode).Select(r => r.FanId).Distinct().Order())
        {
            var rowsForFan = list.Where(r => r.Mode == mode && r.FanId == fanId)
                .OrderBy(r => r.Temps.Count(t => t >= 127))
                .ThenBy(r => r.SensorId)
                .ToList();
            var sensors = rowsForFan
                .Select(r => new FanSensor(r.SensorId, r.Temps.Select(t => t >= 127 ? (int?)null : t).ToArray()))
                .ToList();
            var name = fanId switch { 1 => "CPU", 2 => "GPU", _ => $"Fan {fanId}" };
            result.Add(new FanInfo(name, fanId, rowsForFan[0].Rpm.Select(v => (int)v).ToArray(), sensors));
        }
        return result;
    }

    /// <summary>The stored profile, with the chipset-only steps merged into one idle level (<see cref="FanCurve.FlattenIdle"/>).</summary>
    public async Task<FanProfile> LoadProfileAsync(PerformanceMode mode)
    {
        var profile = FanProfiles.Load(mode, await GetRangesAsync().ConfigureAwait(false), ProbeNativeOk);
        var idle = FanCurve.IdleSteps(await GetFansAsync().ConfigureAwait(false));
        return profile with { Curve = FanCurve.FlattenIdle(profile.Curve, idle) };
    }

    public async Task<ApplyPlan> PlanAsync(PerformanceMode mode)
    {
        var ranges = await GetRangesAsync().ConfigureAwait(false);
        return FanProfiles.Plan(await LoadProfileAsync(mode).ConfigureAwait(false), ranges);
    }

    // ------------------------------------------------------------------------------------------ apply

    /// <summary>
    /// Before the firmware switches to Custom: LLT's PowerModeListener then applies LLT's active God Mode preset,
    /// so that preset must already hold our limits. Its fan table is raised to LLT's minimum (LLT would replace a
    /// lower one with its default); the exact curve is written afterwards by <see cref="ApplyExtrasAsync"/>.
    /// </summary>
    public async Task SyncLltStoreAsync(ApplyPlan plan)
    {
        if (plan.FirmwareMode != PowerModeState.GodMode) return;
        try
        {
            await AsyncHelpers.RunAsync("SyncGodModeStore", async () =>
            {
                var state = await _godMode.GetStateAsync().ConfigureAwait(false);
                if (!state.Presets.TryGetValue(state.ActivePresetId, out var preset)) return;

                preset = preset with
                {
                    CPULongTermPowerLimit = With(preset.CPULongTermPowerLimit, plan, PowerLimit.Pl1),
                    CPUShortTermPowerLimit = With(preset.CPUShortTermPowerLimit, plan, PowerLimit.Pl2),
                    CPUCrossLoadingPowerLimit = With(preset.CPUCrossLoadingPowerLimit, plan, PowerLimit.CrossLoad),
                    CPUTemperatureLimit = With(preset.CPUTemperatureLimit, plan, PowerLimit.CpuTempLimit),
                    GPUTemperatureLimit = With(preset.GPUTemperatureLimit, plan, PowerLimit.GpuTempLimit),
                    GPUTotalProcessingPowerTargetOnAcOffsetFromBaseline = With(preset.GPUTotalProcessingPowerTargetOnAcOffsetFromBaseline, plan, PowerLimit.GpuTppOffset),
                    FanFullSpeed = false,
                };

                if (plan.FanTable is { } table && preset.FanTableInfo is { } info)
                {
                    var lltTable = FanCurve.AtLeast(table, FanCurve.LltMinimum).Select(v => (ushort)v).ToArray();
                    preset = preset with { FanTableInfo = new FanTableInfo(info.Data, new FanTable(lltTable)) };
                }

                var presets = state.Presets.ToDictionary(kv => kv.Key, kv => kv.Key == state.ActivePresetId ? preset : kv.Value);
                await _godMode.SetStateAsync(state with { Presets = presets.AsReadOnly() }).ConfigureAwait(false);
            }, TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            Logger.WriteLine($"LLT God Mode preset synced for {plan.Profile}: {Describe(plan)}");
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"LLT God Mode preset sync failed: {ex.GetType().Name}: {ex.Message}");
        }

        static StepperValue? With(StepperValue? current, ApplyPlan plan, PowerLimit id) =>
            current is { } v && plan.Limits.TryGetValue(id, out var value) ? v.WithValue(value) : current;
    }

    /// <summary>
    /// Writes the plan's limits (with read-back) and fan table after the firmware mode is set. Whatever the previous
    /// plan wrote and this one doesn't is put back to the firmware default (default curve, the mode's default limits).
    /// </summary>
    public async Task<bool> ApplyExtrasAsync(ApplyPlan plan, string reason)
    {
        await _writeLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var previous = _applied;
            var ok = true;
            var ranges = await GetRangesAsync().ConfigureAwait(false);

            var limits = new Dictionary<PowerLimit, int>(plan.Limits);
            if (previous is not null)
                foreach (var id in previous.Limits.Keys.Where(id => !limits.ContainsKey(id)))
                    if (ranges.FirstOrDefault(r => r.Id == id) is { } range)
                        limits[id] = range.DefaultFor(plan.Profile);

            var table = plan.FanTable ?? (previous?.FanTable is not null ? FanCurve.Default : null);

            if (limits.Count > 0 || table is not null)
                Logger.WriteLine($"Apply {plan.Profile} ({reason}): {Describe(plan)}{(plan.FanTable is null && table is not null ? ", fan curve back to default" : "")}");

            foreach (var (id, value) in limits)
                ok &= await WriteLimitAsync(id, value).ConfigureAwait(false);

            if (table is not null)
                ok &= await WriteFanTableAsync(table, "fan_table") is not null;

            _applied = plan.HasExtras ? plan : null;
            UpdateGuard();
            return ok;
        }
        finally
        {
            _writeLock.Release();
        }
    }

    /// <summary>
    /// Entering Custom also raises a WMI mode event, on which LLT applies its own preset in parallel with us. That preset
    /// has LLT's minimum fan table (level 1 where we want 0), and whichever write lands last wins. Write ours once more
    /// when LLT is done. Several calls in a row end in one write.
    /// </summary>
    public async Task ReassertFanTableAsync(string reason)
    {
        try
        {
            var seq = Interlocked.Increment(ref _reassertSeq);
            if (_applied is not { FanTable: { } table, FirmwareMode: PowerModeState.GodMode } plan) return;
            await Task.Delay(ReapplyDelay).ConfigureAwait(false);
            if (seq != Volatile.Read(ref _reassertSeq)) return;

            await _writeLock.WaitAsync().ConfigureAwait(false);
            try
            {
                // The guard's own table stays while it is engaged; its release writes ours again.
                if (!ReferenceEquals(plan, _applied) || _guard.Engaged) return;
                if (await ReadFirmwareModeAsync().ConfigureAwait(false) != PowerModeState.GodMode) return;
                await WriteFanTableAsync(table, $"fan_table (again after {reason})").ConfigureAwait(false);
            }
            finally { _writeLock.Release(); }
        }
        catch (Exception ex)
        {
            Logger.Error("Fan table reassert", ex);
        }
    }

    /// <summary>
    /// The log line for fans that started or stopped between two samples, with the temperatures around it; null if
    /// nothing changed. This is how to tell which sensor started them. Pure, tested.
    /// </summary>
    public static string? DescribeFanChange(SensorReading? before, SensorReading now)
    {
        if (before is null || Running(before) is not { } was || Running(now) is not { } runs || was == runs) return null;
        return $"FANS {(runs ? "STARTED" : "STOPPED")}: CPU fan {Show(before.CpuFanRpm, now.CpuFanRpm)} RPM, GPU fan {Show(before.GpuFanRpm, now.GpuFanRpm)} RPM; " +
               $"CPU {Show(before.CpuTempC, now.CpuTempC)} C, GPU {Show(before.GpuTempC, now.GpuTempC)} C, PCH {Show(before.PchTempC, now.PchTempC)} C";

        static bool? Running(SensorReading r) => r.CpuFanRpm is null && r.GpuFanRpm is null ? null : r.CpuFanRpm > 0 || r.GpuFanRpm > 0;
        static string Show(int? a, int? b) => $"{a?.ToString() ?? "-"} -> {b?.ToString() ?? "-"}";
    }

    /// <summary>
    /// Whose curve the fans follow right now. In a firmware mode (Use native mode) the firmware ignores our table
    /// unless probe A said otherwise, so a start there says nothing about our curve. Pure, tested.
    /// </summary>
    public static string DescribeCurveOwner(ApplyPlan? plan, bool nativeKept) => plan switch
    {
        null => "no custom curve",
        { FirmwareMode: PowerModeState.GodMode } => "our curve (firmware Custom)",
        _ when nativeKept => $"our curve (firmware {plan.FirmwareMode})",
        _ => $"FIRMWARE'S OWN CURVE (firmware {plan.FirmwareMode} ignores ours)",
    };

    /// <summary>Forget the applied plan (the firmware left the mode it was written for, e.g. Fn+Q).</summary>
    public void Forget(string reason)
    {
        if (_applied is null) return;
        Logger.WriteLine($"Custom fan curve / limits no longer active ({reason})");
        _applied = null;
        UpdateGuard();
    }

    private async Task<bool> WriteLimitAsync(PowerLimit id, int value)
    {
        var raw = PowerLimits.RawId(id);
        try
        {
            await AsyncHelpers.RunAsync($"SetLimit {id}", () => HardwareWriteLog.WriteAndVerifyAsync(
                $"limit.{PowerLimits.Key(id)}", value,
                () => WMI.LenovoOtherMethod.SetFeatureValueAsync(raw, value),
                () => WMI.LenovoOtherMethod.GetFeatureValueAsync(raw),
                v => v == value)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Set {PowerLimits.DisplayName(id)} = {value} failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Fan_Set_Table. The firmware has no read for the active table, so the log shows no read-back.</summary>
    internal async Task<int[]?> WriteFanTableAsync(IReadOnlyList<int> curve, string target, byte fsid = 0)
    {
        if (!FanCurve.IsValid(curve))
        {
            Logger.WriteLine($"Refusing invalid fan table {FanCurve.Format(curve)}");
            return null;
        }

        var bytes = FanCurve.ToFirmwareBytes(curve, fsid);
        try
        {
            await AsyncHelpers.RunAsync("Fan_Set_Table", () => HardwareWriteLog.WriteAndVerifyAsync<int>(
                target, $"[{FanCurve.Format(curve)}] fsid={fsid}",
                () => WMI.LenovoFanMethod.FanSetTableAsync(bytes),
                null)).ConfigureAwait(false);
            _lastTableWrite = $"[{FanCurve.Format(curve)}] at {DateTime.Now:HH:mm:ss}";
            return curve.ToArray();
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Fan table write failed: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    internal static async Task<bool> SetFullSpeedAsync(bool on)
    {
        try
        {
            var raw = (uint)CapabilityID.FanFullSpeed;
            await AsyncHelpers.RunAsync("FanFullSpeed", () => HardwareWriteLog.WriteAndVerifyAsync(
                "fan_full_speed", on,
                () => WMI.LenovoOtherMethod.SetFeatureValueAsync(raw, on ? 1 : 0),
                () => WMI.LenovoOtherMethod.GetFeatureValueAsync(raw),
                v => (v != 0) == on)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Fan full speed {on} failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    public async Task<PowerModeState?> ReadFirmwareModeAsync()
    {
        var (ok, state, _) = await AsyncHelpers.TryWithErrorAsync("PowerMode.GetState", _powerMode.GetStateAsync).ConfigureAwait(false);
        return ok ? state : null;
    }

    /// <summary>
    /// LLT re-applies its God Mode preset (with LLT's fan-table minimum) on AC plug-in, and the
    /// firmware may reload its own values. Re-write our extras a few seconds later if their mode is still active.
    /// </summary>
    private async Task ReapplyAfterAsync(string reason)
    {
        try
        {
            if (_applied is not { } plan) return;
            await Task.Delay(ReapplyDelay).ConfigureAwait(false);
            if (!ReferenceEquals(plan, _applied)) return;
            if (await ReadFirmwareModeAsync().ConfigureAwait(false) != plan.FirmwareMode)
            {
                Forget($"firmware mode changed during {reason}");
                return;
            }
            await ApplyExtrasAsync(plan, $"re-apply after {reason}").ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Error("Re-apply", ex);
        }
    }

    // ------------------------------------------------------------------------------------------ safety guard

    private static SafetyGuardPolicy NewGuard() =>
        new(AppConfig.Get("guard_cpu", 95), AppConfig.Get("guard_gpu", 85), pchHot: AppConfig.Get("guard_pch", 80));

    /// <summary>The guard runs (2 s timer, window open or not) whenever the active curve is slower than the firmware's.</summary>
    private void UpdateGuard()
    {
        lock (_guardLock)
        {
            var watch = _applied?.FanTable is { } t && FanCurve.IsBelowDefault(t);
            if (watch && _guardTimer is null)
            {
                _guard = NewGuard();
                _lastReading = null;
                _guardTimer = new System.Threading.Timer(_ => _ = GuardTickAsync(), null, GuardInterval, GuardInterval);
                Logger.WriteLine($"Fan safety guard on (CPU >= {_guard.CpuHot} C, GPU >= {_guard.GpuHot} C or PCH >= {_guard.PchHot} C for 2 samples -> full speed)");
            }
            else if (!watch && _guardTimer is not null)
            {
                _guardTimer.Dispose();
                _guardTimer = null;
                var wasEngaged = _guard.Engaged;
                _guard.Reset();
                Logger.WriteLine("Fan safety guard off (no curve below the firmware default)");
                if (wasEngaged) _ = SetFullSpeedAsync(false);
            }
        }
    }

    private async Task GuardTickAsync()
    {
        if (Interlocked.Exchange(ref _guardBusy, 1) == 1) return;
        try
        {
            var r = await _sensors.ReadAsync().ConfigureAwait(false);
            if (ReferenceEquals(r, SensorReading.Empty)) return; // the window's poll is reading right now: skip, don't count
            if (DescribeFanChange(_lastReading, r) is { } change) Logger.WriteLine($"{change}; {DescribeCurveOwner(_applied, ProbeNativeOk)}, our last table {_lastTableWrite}");
            _lastReading = r;
            var action = _guard.Next(r.CpuTempC, r.GpuTempC, r.PchTempC);
            switch (action)
            {
                case GuardAction.Engage:
                    Logger.WriteLine($"FAN SAFETY GUARD ENGAGED: CPU {r.CpuTempC} C, GPU {r.GpuTempC} C, PCH {r.PchTempC} C. Default curve + full speed.");
                    await _writeLock.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        await WriteFanTableAsync(FanCurve.Default, "guard.fan_table").ConfigureAwait(false);
                        await SetFullSpeedAsync(true).ConfigureAwait(false);
                    }
                    finally { _writeLock.Release(); }
                    GuardChanged?.Invoke(this, true);
                    break;

                case GuardAction.Release:
                    Logger.WriteLine($"Fan safety guard released: CPU {r.CpuTempC} C, GPU {r.GpuTempC} C, PCH {r.PchTempC} C. Custom curve restored.");
                    await _writeLock.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        await SetFullSpeedAsync(false).ConfigureAwait(false);
                        if (_applied?.FanTable is { } table) await WriteFanTableAsync(table, "guard.restore").ConfigureAwait(false);
                    }
                    finally { _writeLock.Release(); }
                    GuardChanged?.Invoke(this, false);
                    break;
            }
        }
        catch (Exception ex)
        {
            Logger.Error("Fan safety guard", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _guardBusy, 0);
        }
    }

    internal static string Describe(ApplyPlan plan)
    {
        var parts = new List<string> { $"firmware {plan.FirmwareMode}{(plan.Virtual ? " (virtual profile)" : "")}" };
        if (plan.FanTable is { } t) parts.Add($"fans [{FanCurve.Format(t)}]");
        if (plan.Limits.Count > 0) parts.Add(string.Join(" ", plan.Limits.Select(kv => $"{PowerLimits.Key(kv.Key)}={kv.Value}")));
        return string.Join(", ", parts);
    }
}

public static class ProbeKeys
{
    public const string NativeOverride = "probe_native_override";
    public const string FanZero = "probe_fan_zero";
    public const string Fsid = "probe_fsid";
    public const string FanStart = "probe_fan_start";
}
