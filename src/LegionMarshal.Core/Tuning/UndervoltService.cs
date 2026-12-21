using System.Text;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib.Utils;

namespace LegionMarshal.Core.Tuning;

public enum UndervoltAvailability
{
    NotIntel,
    NoPawnIo,
    /// <summary>The lock probe said the OC mailbox refuses or ignores offsets. The tab stays: a BIOS setting can unlock it.</summary>
    Locked,
    /// <summary>The probe once said unlocked, but the mailbox refused a write with "OC locked" since this start.</summary>
    LockedAgain,
    /// <summary>Intel + PawnIO, lock probe not run (or inconclusive): the tab shows, writes are disabled.</summary>
    NotProbed,
    Unlocked,
}

public sealed record UndervoltStatus(UndervoltAvailability Availability, string Message)
{
    /// <summary>Show the Advanced tab (hidden only when unsupported; a lock is explained there).</summary>
    public bool Visible => Availability is not (UndervoltAvailability.NotIntel or UndervoltAvailability.NoPawnIo);

    public bool CanApply => Availability == UndervoltAvailability.Unlocked;
}

/// <summary>The OC mailbox answered a write with status 1: the firmware locks voltage offsets.</summary>
public sealed class OcLockedException(string message) : InvalidOperationException(message);

public sealed record TuningProbeResult(string Name, string Verdict, string Details);

/// <summary>
/// Intel CPU undervolt per performance mode (Phase 3) through PawnIO's signed IntelMSR module and the OC mailbox
/// (MSR 0x150, F7). Every write is logged with its mailbox read-back. New values go through a 30 s trial guarded by a
/// crash flag (<see cref="UndervoltSafety"/>). Re-applied and verified on mode change, after resume and on AC change.
/// Nothing is written until the user ticks Apply in a mode whose lock probe said "unlocked" (first launch writes nothing).
/// </summary>
public sealed class UndervoltService
{
    public const string ProbeKey = "probe_uv_lock";
    public const string ProbeDetailsKey = "probe_uv_lock_details";

    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AcReapplyDelay = TimeSpan.FromSeconds(4);

    private readonly PowerModeService _modes;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly object _trialLock = new();
    private readonly CrashFlagStore _flag = new(Path.Combine(Paths.AppDataDir, "undervolt-trial.txt"));

    private PawnIoMsr? _msr;
    private string _openDetail = "not opened yet";
    private UndervoltValues? _applied;
    private UndervoltTrial? _trial;
    private System.Threading.Timer? _trialTimer;
    private volatile bool _started;
    private volatile bool _lockedNow;
    private volatile bool _lastWriteOk = true;

    /// <summary>What to tell the user when the CPU refuses offsets (found on the 16IAX10, 2026-12-13 and 12-21).</summary>
    public const string LockHint = "The BIOS locks voltage offsets: turn on \"Legion Optimization\" in the BIOS setup, save and restart. " +
                                   "The BIOS can lose that setting, for example after a full power loss.";

    /// <summary>Raised when a ticked undervolt could not be written because the BIOS locks it. Once per lock, thread-pool thread.</summary>
    public event EventHandler? LockDetected;

    /// <summary>Raised (thread-pool thread) when a trial starts, is confirmed or ends, or values were written.</summary>
    public event EventHandler? StateChanged;

    public UndervoltService(PowerModeService modes, PowerSourceService power)
    {
        _modes = modes;
        modes.ModeChanged += async (_, mode) =>
        {
            try
            {
                if (_started) await ApplyAsync(mode, "mode change").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Logger.Error("Mode change handler", ex);
            }
        };
        power.Resumed += async (_, _) => await ReverifyAsync("resume", PowerSourceService.SleepTransition + TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        power.Changed += async (_, _) => await ReverifyAsync("power source change", AcReapplyDelay).ConfigureAwait(false);
    }

    public string CrashFlagPath => _flag.FilePath;

    /// <summary>The values written last (null = nothing written this session).</summary>
    public UndervoltValues? Applied => _applied;

    public UndervoltTrial? Trial => _trial;

    public string DriverDetail => _openDetail;

    public UndervoltStatus GetStatus()
    {
        if (CpuInfo.Vendor != CpuVendor.Intel)
            return new UndervoltStatus(UndervoltAvailability.NotIntel, CpuInfo.Vendor == CpuVendor.Amd ? AmdCurveOptimizer.Reason : "Not an Intel CPU.");
        if (!IsPawnIoInstalled())
            return new UndervoltStatus(UndervoltAvailability.NoPawnIo, "PawnIO is not installed (https://pawnio.eu).");

        var probe = AppConfig.GetString(ProbeKey);
        return probe switch
        {
            "unlocked" when _lockedNow => new UndervoltStatus(UndervoltAvailability.LockedAgain, $"Undervolt not active. {LockHint} Your values are kept and written again once it is unlocked."),
            "unlocked" => new UndervoltStatus(UndervoltAvailability.Unlocked, "Lock probe: unlocked."),
            "locked" => new UndervoltStatus(UndervoltAvailability.Locked, $"Lock probe: locked. {LockHint} Then run the lock probe again."),
            null => new UndervoltStatus(UndervoltAvailability.NotProbed, "Run the lock probe once before the first undervolt (Probes... or the button below)."),
            _ => new UndervoltStatus(UndervoltAvailability.NotProbed, $"Last lock probe: \"{probe}\". Run it again before undervolting."),
        };
    }

    private static bool IsPawnIoInstalled()
    {
        try { return PawnIOHelper.IsPawnIOInstalled(); }
        catch { return false; }
    }

    // ------------------------------------------------------------------------------------------ startup / quit

    /// <summary>
    /// Called once at app start, after the mode is known. Handles a crash flag left by the last run (stock voltages,
    /// Apply unticked, returns a message for the user), then applies the current mode if its Apply box is ticked.
    /// </summary>
    public async Task<string?> StartupAsync()
    {
        string? message = null;
        var flag = _flag.Read();
        if (UndervoltSafety.OnStartup(flag) == UndervoltStartup.CrashRecovery && flag is not null)
        {
            var profile = UndervoltProfiles.Load(flag.Mode);
            var restore = UndervoltSafety.AfterCrash(profile);
            UndervoltProfiles.SetApply(flag.Mode, false);
            UndervoltProfiles.SaveValues(flag.Mode, restore);
            _flag.Clear();
            Logger.WriteLine($"UNDERVOLT CRASH RECOVERY: the last run ended within 30 s of applying {flag.Values} in {flag.Mode} " +
                             $"(started {flag.StartedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}). Stock voltages; Apply unticked for {flag.Mode}; sliders set to {restore}.");

            // If only the app died (no reboot), the offset is still active: put stock back.
            if (GetStatus().CanApply) await WriteAsync(UndervoltValues.Stock, "crash recovery").ConfigureAwait(false);

            message = $"The last session ended within 30 seconds of applying an undervolt ({flag.Values}, {ModeMapping.DisplayName(flag.Mode)}). " +
                      $"That value is treated as unstable: voltages are back to stock and \"Apply Undervolt\" is unticked for {ModeMapping.DisplayName(flag.Mode)}. " +
                      $"The sliders show {(restore.IsStock ? "stock (0 mV)" : $"the last confirmed values ({restore})")}.";
        }

        _started = true;
        if (_modes.Current is { } mode) await ApplyAsync(mode, "startup").ConfigureAwait(false);
        return message;
    }

    /// <summary>Normal Quit: a running trial is not confirmed, but it wasn't a crash either. Clears the flag.</summary>
    public void Shutdown()
    {
        lock (_trialLock)
        {
            if (_trial is { } t)
            {
                Logger.WriteLine($"Undervolt trial {t.Values} ({t.Mode}) interrupted by Quit: not confirmed, crash flag cleared");
                _trial = null;
                _trialTimer?.Dispose();
                _trialTimer = null;
                _flag.Clear();
            }
        }
        _msr?.Dispose();
    }

    // ------------------------------------------------------------------------------------------ apply

    /// <summary>The Advanced tab changed values or Apply for <paramref name="mode"/>: write them if it is the active mode.</summary>
    public Task<bool> ApplyEditedAsync(PerformanceMode mode) =>
        _modes.Current == mode ? ApplyAsync(mode, "Advanced tab") : Task.FromResult(true);

    /// <summary>
    /// Makes the hardware match the mode's target (ticked values, otherwise stock). Nothing is written while the app
    /// never wrote anything and the target is stock. <paramref name="verify"/> reads the offsets first and only writes
    /// on a mismatch (after resume / AC change).
    /// </summary>
    public async Task<bool> ApplyAsync(PerformanceMode mode, string reason, bool verify = false)
    {
        if (!_started) return true;
        var status = GetStatus();
        var profile = UndervoltProfiles.Load(mode);
        var target = status.CanApply ? profile.Target : UndervoltValues.Stock;

        if (_applied is null && target.IsStock) return true;      // never touched: first launch writes nothing
        if (_applied == target && _lastWriteOk && !verify) return true;

        if (verify && _applied == target)
        {
            var current = await ReadAsync().ConfigureAwait(false);
            if (current is null) return false;
            if (UndervoltSafety.Matches(target.CoreMv, current.CoreMv) && UndervoltSafety.Matches(target.CacheMv, current.CacheMv))
            {
                Logger.WriteLine($"Undervolt verified after {reason}: {current}");
                return true;
            }
            Logger.WriteLine($"Undervolt lost after {reason}: read {current}, expected {target}. Writing again.");
        }

        if (UndervoltSafety.NeedsTrial(target, profile.Confirmed)) BeginTrial(mode, target);
        else CancelTrial($"{mode}: {(target.IsStock ? "stock" : "confirmed values")} now");

        Logger.WriteLine($"Undervolt {mode} ({reason}): {target}{(profile.Apply && !status.CanApply ? " (Apply ticked but the lock probe hasn't said unlocked: stock)" : "")}");
        var ok = await WriteAsync(target, reason).ConfigureAwait(false);
        if (!ok) CancelTrial("write failed");
        return ok;
    }

    /// <summary>"Reset to stock": 0 mV on both planes now, Apply unticked in every mode.</summary>
    public async Task<bool> ResetToStockAsync()
    {
        foreach (var mode in Enum.GetValues<PerformanceMode>()) UndervoltProfiles.SetApply(mode, false);
        CancelTrial("reset to stock");
        Logger.WriteLine("Undervolt: reset to stock (user), Apply unticked in every mode");
        if (!GetStatus().CanApply && _applied is null) return true;
        return await WriteAsync(UndervoltValues.Stock, "reset to stock").ConfigureAwait(false);
    }

    private async Task ReverifyAsync(string reason, TimeSpan delay)
    {
        try
        {
            if (!_started || _applied is null) return;
            await Task.Delay(delay).ConfigureAwait(false);
            if (_modes.Current is { } mode) await ApplyAsync(mode, reason, verify: true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Error("Undervolt re-verify", ex);
        }
    }

    private async Task<bool> WriteAsync(UndervoltValues values, string reason)
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var msr = Open();
            if (msr is null)
            {
                Logger.WriteLine($"Undervolt ({reason}) not written: {_openDetail}");
                return false;
            }
            var client = new OcMailboxClient(msr);
            var ok = await WritePlaneAsync(client, VoltagePlane.Core, values.CoreMv).ConfigureAwait(false);
            if (!_lockedNow) ok &= await WritePlaneAsync(client, VoltagePlane.Cache, values.CacheMv).ConfigureAwait(false);
            _lastWriteOk = ok;
            if (_lockedNow)
            {
                // Only a BIOS change and a reboot help: stop trying on every mode change and say so once.
                _applied = null;
                Logger.WriteLine($"UNDERVOLT LOCKED ({reason}): {values} not written, no further attempts until the next start. {LockHint}");
                return false;
            }
            _applied = values;
            return ok;
        }
        finally
        {
            _lock.Release();
            RaiseChanged();
            if (_lockedNow)
            {
                try { LockDetected?.Invoke(this, EventArgs.Empty); }
                catch (Exception ex) { Logger.Error("Undervolt LockDetected handler", ex); }
            }
        }
    }

    private async Task<bool> WritePlaneAsync(OcMailboxClient client, VoltagePlane plane, int mv)
    {
        var target = plane == VoltagePlane.Core ? "uv.core" : "uv.cache";
        try
        {
            var read = await AsyncHelpers.RunAsync($"OC mailbox {plane}", () => HardwareWriteLog.WriteAndVerifyAsync<int?>(
                target, $"{mv} mV",
                () =>
                {
                    var r = client.WriteOffset(plane, mv);
                    if (r.IsLocked) throw new OcLockedException($"mailbox: {r.Describe()}");
                    if (!r.Ok) throw new InvalidOperationException($"mailbox: {r.Describe()}");
                    return Task.CompletedTask;
                },
                () =>
                {
                    var r = client.ReadOffset(plane);
                    return Task.FromResult(r.Ok ? r.OffsetMv : (int?)null);
                },
                v => v is { } x && UndervoltSafety.Matches(mv, x)), WriteTimeout).ConfigureAwait(false);
            return read is { } value && UndervoltSafety.Matches(mv, value);
        }
        catch (OcLockedException)
        {
            _lockedNow = true; // the HW WRITE FAILED line has the details
            return false;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Undervolt {plane} = {mv} mV failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Current core / cache offsets from the mailbox (null if it can't be read).</summary>
    public async Task<UndervoltValues?> ReadAsync()
    {
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var msr = Open();
            if (msr is null) return null;
            var client = new OcMailboxClient(msr);
            return await AsyncHelpers.TryAsync("OC mailbox read", () =>
            {
                var core = client.ReadOffset(VoltagePlane.Core);
                var cache = client.ReadOffset(VoltagePlane.Cache);
                if (!core.Ok || !cache.Ok)
                {
                    Logger.WriteLine($"Undervolt read failed: core {core.Describe()}, cache {cache.Describe()}");
                    return Task.FromResult<UndervoltValues?>(null);
                }
                return Task.FromResult<UndervoltValues?>(new UndervoltValues(core.OffsetMv, cache.OffsetMv));
            }, null, WriteTimeout).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    private PawnIoMsr? Open()
    {
        if (_msr is not null) return _msr;
        var result = PawnIoMsr.TryOpen(out var msr, out var detail);
        _openDetail = $"{result}: {detail}";
        Logger.WriteLine($"PawnIO IntelMSR: {_openDetail}");
        _msr = msr;
        return msr;
    }

    // ------------------------------------------------------------------------------------------ trial

    private void BeginTrial(PerformanceMode mode, UndervoltValues values)
    {
        lock (_trialLock)
        {
            _trialTimer?.Dispose();
            var trial = new UndervoltTrial(mode, values, DateTime.UtcNow);
            try
            {
                _flag.Write(trial); // before the MSR write, flushed to disk
            }
            catch (Exception ex)
            {
                Logger.Error("Undervolt crash flag write", ex);
            }
            _trial = trial;
            _trialTimer = new System.Threading.Timer(_ => ConfirmTrial(trial), null, UndervoltSafety.TrialPeriod, Timeout.InfiniteTimeSpan);
            Logger.WriteLine($"UNDERVOLT TRIAL {values} in {mode}: crash flag written ({_flag.FilePath}); becomes persistent after {UndervoltSafety.TrialPeriod.TotalSeconds:0} s without a crash");
        }
    }

    private void ConfirmTrial(UndervoltTrial trial)
    {
        lock (_trialLock)
        {
            if (!ReferenceEquals(_trial, trial)) return;
            _trialTimer?.Dispose();
            _trialTimer = null;
            _trial = null;
            if (_applied != trial.Values || !UndervoltSafety.HasSurvived(trial, DateTime.UtcNow))
            {
                _flag.Clear();
                Logger.WriteLine($"Undervolt trial {trial.Values} ({trial.Mode}) ended without confirmation (values changed)");
            }
            else
            {
                UndervoltProfiles.SetConfirmed(trial.Mode, trial.Values);
                _flag.Clear();
                Logger.WriteLine($"Undervolt {trial.Values} in {trial.Mode} ran {UndervoltSafety.TrialPeriod.TotalSeconds:0} s without a crash: confirmed (persistent)");
            }
        }
        RaiseChanged();
    }

    private void CancelTrial(string reason)
    {
        lock (_trialLock)
        {
            if (_trial is not { } t) return;
            _trialTimer?.Dispose();
            _trialTimer = null;
            _trial = null;
            _flag.Clear();
            Logger.WriteLine($"Undervolt trial {t.Values} ({t.Mode}) cancelled: {reason}");
        }
    }

    private void RaiseChanged()
    {
        try { StateChanged?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { Logger.Error("Undervolt StateChanged handler", ex); }
    }

    // ------------------------------------------------------------------------------------------ lock probe

    public static string? LastProbe => AppConfig.GetString(ProbeKey);

    /// <summary>
    /// Lock probe (user-started): per-plane read, 0 mV write + read-back, then −10 mV on core and cache with read-back
    /// and a VID comparison (MSR 0x198), then the previous offsets are put back. The crash flag covers the −10 mV step.
    /// Verdicts: unlocked, locked, inconclusive, unavailable.
    /// </summary>
    public async Task<TuningProbeResult> RunLockProbeAsync(IProgress<string>? progress = null)
    {
        Logger.WriteLine("PROBE UndervoltLock: start (user clicked)");
        TuningProbeResult result;
        try
        {
            result = await AsyncHelpers.RunAsync("Undervolt lock probe", () => Task.FromResult(LockProbe(progress)), TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            result = new TuningProbeResult("Undervolt lock", "error", $"{ex.GetType().Name}: {ex.Message}");
        }

        Logger.WriteLine($"PROBE UndervoltLock: {result.Verdict} | {result.Details.Replace(Environment.NewLine, " | ")}");
        if (result.Verdict is "unlocked" or "locked" or "inconclusive")
        {
            AppConfig.Set(ProbeKey, result.Verdict);
            if (result.Verdict == "unlocked") _lockedNow = false;
            AppConfig.Set(ProbeDetailsKey, result.Details.Replace(Environment.NewLine, " | "));
        }
        RaiseChanged();

        // The probe may just have found that a ticked undervolt can be written (again).
        if (_started && result.Verdict == "unlocked" && _applied is null && _modes.Current is { } mode)
            await ApplyAsync(mode, "lock probe: unlocked").ConfigureAwait(false);
        return result;
    }

    private TuningProbeResult LockProbe(IProgress<string>? progress)
    {
        const string name = "Undervolt lock";
        if (CpuInfo.Vendor != CpuVendor.Intel) return new TuningProbeResult(name, "not run", "Not an Intel CPU.");

        // The probe owns the crash flag while it runs; a trial in progress ends unconfirmed (its values are put back below).
        CancelTrial("lock probe");
        _lock.Wait();
        var wroteFlag = false;
        UndervoltValues? before = null;
        OcMailboxClient? client = null;
        var d = new StringBuilder();
        try
        {
            var msr = Open();
            if (msr is null) return new TuningProbeResult(name, "unavailable", _openDetail);
            client = new OcMailboxClient(msr);
            d.AppendLine($"CPU: {CpuInfo.Name}");

            progress?.Report("Reading the voltage planes...");
            foreach (var plane in Enum.GetValues<VoltagePlane>())
                d.AppendLine($"read {plane}: {client.ReadOffset(plane).Describe()}");

            var core0 = client.ReadOffset(VoltagePlane.Core);
            var cache0 = client.ReadOffset(VoltagePlane.Cache);
            if (!core0.Ok || !cache0.Ok)
            {
                var locked = core0.Status is 1 or 5 || cache0.Status is 1 or 5;
                return new TuningProbeResult(name, locked ? "locked" : "inconclusive", d.ToString().TrimEnd());
            }
            before = new UndervoltValues(core0.OffsetMv, cache0.OffsetMv);

            progress?.Report("Writing 0 mV...");
            var w0Core = client.WriteOffset(VoltagePlane.Core, 0);
            var w0Cache = client.WriteOffset(VoltagePlane.Cache, 0);
            var r0Core = client.ReadOffset(VoltagePlane.Core);
            var r0Cache = client.ReadOffset(VoltagePlane.Cache);
            d.AppendLine($"write 0 mV: core {w0Core.Describe()} -> read {r0Core.Describe()}; cache {w0Cache.Describe()} -> read {r0Cache.Describe()}");
            var vidStock = SampleVid(msr);
            d.AppendLine($"VID at 0 mV: {FormatVid(vidStock)}");

            progress?.Report("Writing -10 mV (a few seconds)...");
            try { _flag.Write(new UndervoltTrial(_modes.Current ?? PerformanceMode.Balanced, new UndervoltValues(-10, -10), DateTime.UtcNow)); wroteFlag = true; }
            catch (Exception ex) { Logger.Error("Probe crash flag", ex); }
            var w10Core = client.WriteOffset(VoltagePlane.Core, -10);
            var w10Cache = client.WriteOffset(VoltagePlane.Cache, -10);
            var r10Core = client.ReadOffset(VoltagePlane.Core);
            var r10Cache = client.ReadOffset(VoltagePlane.Cache);
            d.AppendLine($"write -10 mV: core {w10Core.Describe()} -> read {r10Core.Describe()}; cache {w10Cache.Describe()} -> read {r10Cache.Describe()}");
            var vidUv = SampleVid(msr);
            d.AppendLine($"VID at -10 mV: {FormatVid(vidUv)}" + (vidStock is { } a && vidUv is { } b ? $" (change {b - a:+0.0;-0.0} mV; idle VID is noisy, informational)" : ""));

            var verdict = UndervoltProbeVerdict.From(w10Core, r10Core, w10Cache, r10Cache);
            return new TuningProbeResult(name, verdict, d.ToString().TrimEnd());
        }
        finally
        {
            if (client is not null)
            {
                var restore = before ?? UndervoltValues.Stock;
                var rc = client.WriteOffset(VoltagePlane.Core, restore.CoreMv);
                var rk = client.WriteOffset(VoltagePlane.Cache, restore.CacheMv);
                Logger.WriteLine($"PROBE UndervoltLock: restored {restore} (core {rc.Describe()}, cache {rk.Describe()})");
            }
            if (wroteFlag) _flag.Clear();
            _lock.Release();
        }
    }

    /// <summary>Average core VID over about 2 s (20 samples of MSR 0x198 on CPU 0).</summary>
    private static double? SampleVid(IMsrAccess msr)
    {
        var samples = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            if (msr.TryRead(IntelOcMailbox.PerfStatusMsr, out var v)) samples.Add(IntelOcMailbox.DecodeVidMillivolts(v));
            Thread.Sleep(100);
        }
        return samples.Count == 0 ? null : samples.Average();
    }

    private static string FormatVid(double? mv) => mv is { } v ? $"{v:0.0} mV" : "<0x198 not readable>";

    /// <summary>Read-only facts for the diagnostics report (opens PawnIO when elevated; reads 0x150 / 0x198 only, no command).</summary>
    public string DiagnosticsText()
    {
        var sb = new StringBuilder();
        var status = GetStatus();
        sb.AppendLine($"CPU: {CpuInfo.Name} (vendor {CpuInfo.VendorString})");
        sb.AppendLine($"Undervolt: {status.Availability} ({status.Message})");
        sb.AppendLine($"AMD Curve Optimizer: {(AmdCurveOptimizer.IsAvailable ? "available" : "hidden")} ({AmdCurveOptimizer.Reason})");
        sb.AppendLine($"Lock probe: {LastProbe ?? "not run"}");
        if (AppConfig.GetString(ProbeDetailsKey) is { } details) sb.AppendLine($"Lock probe details: {details}");
        sb.AppendLine($"Applied this session: {_applied?.ToString() ?? "nothing"}; trial: {(_trial is { } t ? $"{t.Values} in {t.Mode} since {t.StartedUtc.ToLocalTime():HH:mm:ss}" : "none")}");
        sb.AppendLine($"Crash flag file: {(File.Exists(_flag.FilePath) ? "PRESENT" : "absent")} ({_flag.FilePath})");
        foreach (var mode in Enum.GetValues<PerformanceMode>())
        {
            var p = UndervoltProfiles.Load(mode);
            sb.AppendLine($"  {mode,-9} values {p.Values}, apply={p.Apply}, confirmed={p.Confirmed?.ToString() ?? "-"}");
        }

        if (status.Availability is UndervoltAvailability.NotIntel or UndervoltAvailability.NoPawnIo) return sb.ToString();
        if (!_lock.Wait(TimeSpan.FromSeconds(5))) return sb.AppendLine("PawnIO: busy").ToString();
        try
        {
            var msr = Open();
            sb.AppendLine($"PawnIO IntelMSR: {_openDetail}");
            if (msr is null) return sb.ToString();
            sb.AppendLine(msr.TryRead(IntelOcMailbox.MailboxMsr, out var mailbox)
                ? $"MSR 0x150 (last mailbox value, no command sent): 0x{mailbox:X16}, plane {IntelOcMailbox.DecodePlane(mailbox)}, offset {IntelOcMailbox.DecodeOffsetMillivolts(mailbox)} mV, status {IntelOcMailbox.StatusName(IntelOcMailbox.DecodeStatus(mailbox))}"
                : "MSR 0x150: read refused");
            sb.AppendLine(msr.TryRead(IntelOcMailbox.PerfStatusMsr, out var perf)
                ? $"MSR 0x198 VID (CPU 0): {IntelOcMailbox.DecodeVidMillivolts(perf):0.0} mV"
                : "MSR 0x198: read refused");
        }
        finally
        {
            _lock.Release();
        }
        return sb.ToString();
    }
}

/// <summary>Lock-probe verdict from the −10 mV write and its read-back (pure, unit-tested).</summary>
public static class UndervoltProbeVerdict
{
    public static string From(MailboxResult writeCore, MailboxResult readCore, MailboxResult writeCache, MailboxResult readCache)
    {
        if (writeCore.Status is 1 or 5 || writeCache.Status is 1 or 5) return "locked";
        if (!writeCore.Ok || !readCore.Ok || !writeCache.Ok || !readCache.Ok) return "inconclusive";
        var core = UndervoltSafety.Matches(-10, readCore.OffsetMv);
        var cache = UndervoltSafety.Matches(-10, readCache.OffsetMv);
        if (core && cache) return "unlocked";
        if (readCore.OffsetMv == 0 && readCache.OffsetMv == 0) return "locked"; // accepted, then ignored (undervolt protection)
        return "inconclusive";
    }
}
