// Clock offsets and clock limit follow G-Helper (https://github.com/seerge/g-helper, app/Gpu/NVidia/NvidiaGpuControl.cs), GPL-3.0.
using System.Diagnostics;
using System.Text;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Hardware;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LegionMarshal.Core.Util;
using NvAPIWrapper.GPU;
using NvAPIWrapper.Native;
using NvAPIWrapper.Native.Exceptions;
using NvAPIWrapper.Native.GPU;
using NvAPIWrapper.Native.GPU.Structures;

namespace LegionMarshal.Core.Tuning;

/// <summary>
/// NVIDIA core / memory clock offsets and core clock limit per performance mode (Phase 3). Own NVAPI adapter (LLT's
/// <c>GPUOverclockController</c> clamps the core offset to 0..+500, F8), ranges from the driver's P0 DeltaRange.
/// NVAPI is never touched while the dGPU is off (Eco, checked through WMI by <see cref="NvidiaGpu.IsActive"/>); a write
/// that can't happen then is done when the dGPU comes back. The clock limit uses nvidia-smi -lgc / -rgc like G-Helper.
/// </summary>
public sealed class GpuTuningService
{
    public const string ProbeKey = "probe_nv_range";
    private static readonly TimeSpan NvTimeout = TimeSpan.FromSeconds(10);
    private static readonly string NvidiaSmi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");

    private readonly PowerModeService _modes;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private GpuTuningRanges? _ranges;
    private GpuClocks? _applied;
    private volatile bool _started;
    private volatile bool _deferred;

    public event EventHandler? StateChanged;

    public GpuTuningService(PowerModeService modes, PowerSourceService power, GpuModeService gpuModes)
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
        gpuModes.DgpuNotified += async (_, available) =>
        {
            if (available && (_deferred || _applied is not null)) await ReverifyAsync("dGPU connected", TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        };
        power.Resumed += async (_, _) => await ReverifyAsync("resume", PowerSourceService.SleepTransition + TimeSpan.FromSeconds(3)).ConfigureAwait(false);
        power.Changed += async (_, _) => await ReverifyAsync("power source change", TimeSpan.FromSeconds(4)).ConfigureAwait(false);
    }

    public GpuClocks? Applied => _applied;

    public bool Deferred => _deferred;

    /// <summary>Ranges for the GPU tab; null when there is no active NVIDIA dGPU (Eco) or NVAPI fails. Cached once read.</summary>
    public async Task<GpuTuningRanges?> GetRangesAsync()
    {
        if (NvidiaGpu.IsActive() != true) return null;
        if (_ranges is not null) return _ranges;
        var ranges = await AsyncHelpers.TryAsync("NVAPI ranges", () => Task.FromResult(ReadRanges()), null, NvTimeout).ConfigureAwait(false);
        if (ranges is not null)
        {
            _ranges = ranges;
            Logger.WriteLine($"NVIDIA tuning: {ranges.GpuName}, driver P0 core {ranges.DriverCore}, memory {ranges.DriverMemory}; " +
                             $"offered core {ranges.Core}, memory {ranges.Memory}; clock limit {(ranges.MaxClockSupported ? "via nvidia-smi" : "unavailable (no nvidia-smi)")}");
        }
        return ranges;
    }

    private static GpuTuningRanges? ReadRanges()
    {
        var gpu = NvidiaGpu.GetGpu();
        if (gpu is null) return null;
        var states = GPUApi.GetPerformanceStates20(gpu.Handle);
        if (!states.Clocks.TryGetValue(PerformanceStateId.P0_3DPerformance, out var p0)) return null;
        var core = p0.FirstOrDefault(c => c.DomainId == PublicClockDomain.Graphics);
        var memory = p0.FirstOrDefault(c => c.DomainId == PublicClockDomain.Memory);

        ClockRange Driver(NvAPIWrapper.Native.Interfaces.GPU.IPerformanceStates20ClockEntry? c) =>
            c is null ? ClockRange.None : new ClockRange(c.FrequencyDeltaInkHz.DeltaRange.Minimum / 1000, c.FrequencyDeltaInkHz.DeltaRange.Maximum / 1000);
        ClockRange Offered(NvAPIWrapper.Native.Interfaces.GPU.IPerformanceStates20ClockEntry? c, ClockRange cap) =>
            c is null ? ClockRange.None : GpuTuning.Effective(c.FrequencyDeltaInkHz.DeltaRange.Minimum, c.FrequencyDeltaInkHz.DeltaRange.Maximum, c.IsEditable && states.IsEditable, cap);

        return new GpuTuningRanges(gpu.FullName, Offered(core, GpuTuning.CoreCap), Offered(memory, GpuTuning.MemoryCap),
            Driver(core), Driver(memory), File.Exists(NvidiaSmi));
    }

    /// <summary>Called once at app start after the mode is known: applies the current mode if its Apply box is ticked.</summary>
    public async Task StartupAsync()
    {
        _started = true;
        if (_modes.Current is { } mode) await ApplyAsync(mode, "startup").ConfigureAwait(false);
    }

    /// <summary>The GPU tab changed this mode's clocks or Apply: write them if it is the active mode.</summary>
    public Task<bool> ApplyEditedAsync(PerformanceMode mode) =>
        _modes.Current == mode ? ApplyAsync(mode, "GPU tab") : Task.FromResult(true);

    /// <summary>
    /// Makes the driver match the mode's target (ticked values, otherwise stock). Nothing is written while the app
    /// never wrote anything and the target is stock. <paramref name="verify"/> reads the offsets first and only writes
    /// on a mismatch.
    /// </summary>
    public async Task<bool> ApplyAsync(PerformanceMode mode, string reason, bool verify = false)
    {
        if (!_started) return true;
        var target = GpuTuning.Normalize(GpuTuning.Load(mode).Target, _ranges);
        if (_applied is null && target.IsStock) return true;
        if (_applied == target && !verify && !_deferred) return true;

        if (NvidiaGpu.IsActive() != true)
        {
            if (!_deferred) Logger.WriteLine($"GPU clocks for {mode} ({reason}) deferred: dGPU is off (Eco or disconnected)");
            _deferred = true;
            return false;
        }

        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var gpu = NvidiaGpu.GetGpu();
            if (gpu is null)
            {
                _deferred = true;
                return false;
            }
            _deferred = false;

            var previous = _applied;
            var ok = true;

            var current = await AsyncHelpers.TryAsync("NVAPI read offsets", () => Task.FromResult<(int, int)?>(ReadOffsets(gpu)), null, NvTimeout).ConfigureAwait(false);
            var offsetsNeeded = previous is not null || target.CoreMhz != 0 || target.MemoryMhz != 0;
            if (offsetsNeeded && current is { } c && GpuTuning.OffsetsMatch(target, c.Item1, c.Item2) && (verify || previous is not null && previous.SameOffsets(target)))
            {
                if (verify) Logger.WriteLine($"GPU offsets verified after {reason}: core {c.Item1} MHz, memory {c.Item2} MHz");
            }
            else if (offsetsNeeded)
            {
                if (verify && current is { } lost) Logger.WriteLine($"GPU offsets lost after {reason}: read core {lost.Item1}, memory {lost.Item2} MHz. Writing again.");
                Logger.WriteLine($"GPU clocks {mode} ({reason}): {target}");
                ok &= await WriteOffsetsAsync(gpu, target).ConfigureAwait(false);
            }

            var limitNeeded = (previous?.MaxClockMhz ?? 0) != target.MaxClockMhz || (verify && target.MaxClockMhz != 0);
            if (limitNeeded && File.Exists(NvidiaSmi)) ok &= await WriteMaxClockAsync(gpu, target.MaxClockMhz).ConfigureAwait(false);

            _applied = target;
            return ok;
        }
        finally
        {
            _lock.Release();
            try { StateChanged?.Invoke(this, EventArgs.Empty); }
            catch (Exception ex) { Logger.Error("GPU tuning StateChanged handler", ex); }
        }
    }

    private async Task ReverifyAsync(string reason, TimeSpan delay)
    {
        try
        {
            if (!_started || (_applied is null && !_deferred)) return;
            await Task.Delay(delay).ConfigureAwait(false);
            if (_modes.Current is { } mode) await ApplyAsync(mode, reason, verify: true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Error("GPU clocks re-verify", ex);
        }
    }

    private static (int core, int memory) ReadOffsets(PhysicalGPU gpu)
    {
        var p0 = GPUApi.GetPerformanceStates20(gpu.Handle).Clocks[PerformanceStateId.P0_3DPerformance];
        int Delta(PublicClockDomain d) => (p0.FirstOrDefault(c => c.DomainId == d)?.FrequencyDeltaInkHz.DeltaValue ?? 0) / 1000;
        return (Delta(PublicClockDomain.Graphics), Delta(PublicClockDomain.Memory));
    }

    private static async Task<bool> WriteOffsetsAsync(PhysicalGPU gpu, GpuClocks target)
    {
        try
        {
            var read = await AsyncHelpers.RunAsync("NVAPI SetPerformanceStates20", () => HardwareWriteLog.WriteAndVerifyAsync<string>(
                "gpu.offsets", $"core {target.CoreMhz} MHz, memory {target.MemoryMhz} MHz",
                () =>
                {
                    var clocks = new[]
                    {
                        new PerformanceStates20ClockEntryV1(PublicClockDomain.Graphics, new PerformanceStates20ParameterDelta(target.CoreMhz * 1000)),
                        new PerformanceStates20ClockEntryV1(PublicClockDomain.Memory, new PerformanceStates20ParameterDelta(target.MemoryMhz * 1000)),
                    };
                    var state = new PerformanceStates20InfoV1.PerformanceState20(PerformanceStateId.P0_3DPerformance, clocks, []);
                    GPUApi.SetPerformanceStates20(gpu.Handle, new PerformanceStates20InfoV1([state], (uint)clocks.Length, 0));
                    return Task.CompletedTask;
                },
                async () =>
                {
                    (int core, int memory) read;
                    try
                    {
                        read = ReadOffsets(gpu);
                    }
                    catch (NVIDIAApiException) // NVAPI_GPU_NOT_POWERED while the dGPU wakes up (seen 2026-12-17)
                    {
                        await Task.Delay(1500).ConfigureAwait(false);
                        read = ReadOffsets(gpu);
                    }
                    return $"core {read.core} MHz, memory {read.memory} MHz";
                },
                r => r == $"core {target.CoreMhz} MHz, memory {target.MemoryMhz} MHz"), NvTimeout).ConfigureAwait(false);
            return read == $"core {target.CoreMhz} MHz, memory {target.MemoryMhz} MHz";
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"GPU offsets {target} failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>nvidia-smi -lgc 0,max (or -rgc for the default). Read-back: NVAPI clock boost lock, as G-Helper reads it.</summary>
    private static async Task<bool> WriteMaxClockAsync(PhysicalGPU gpu, int maxClock)
    {
        try
        {
            var read = await AsyncHelpers.RunAsync("nvidia-smi clock limit", () => HardwareWriteLog.WriteAndVerifyAsync<int>(
                "gpu.max_clock", maxClock == 0 ? "default (-rgc)" : $"{maxClock} MHz (-lgc 0,{maxClock})",
                () => RunNvidiaSmiAsync(maxClock == 0 ? "-rgc" : $"-lgc 0,{maxClock}"),
                () => Task.FromResult(ReadClockLimit(gpu)),
                v => v == maxClock), TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            if (read < 0) Logger.WriteLine("GPU clock limit: the NVAPI boost lock can't be read on this driver; check the clock under load instead");
            return read == maxClock || read < 0;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"GPU clock limit {maxClock} failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>G-Helper's reading of the clock limit (first boost lock entry, /1000). -1 = not readable.</summary>
    private static int ReadClockLimit(PhysicalGPU gpu)
    {
        try { return (int)(GPUApi.GetClockBoostLock(gpu.Handle).ClockBoostLocks[0].VoltageInMicroV / 1000); }
        catch { return -1; }
    }

    private static async Task RunNvidiaSmiAsync(string arguments)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo(NvidiaSmi, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
        var output = ((await stdout.ConfigureAwait(false)) + (await stderr.ConfigureAwait(false))).Trim().Replace(Environment.NewLine, " ");
        Logger.WriteLine($"nvidia-smi {arguments}: exit {process.ExitCode}: {output}");
        if (process.ExitCode != 0) throw new InvalidOperationException($"nvidia-smi exit {process.ExitCode}: {output}");
    }

    // ------------------------------------------------------------------------------------------ probe / diagnostics

    /// <summary>Read-only probe: the driver's P0 DeltaRange for core and memory. Wakes the dGPU briefly; never in Eco.</summary>
    public async Task<TuningProbeResult> RunRangeProbeAsync()
    {
        Logger.WriteLine("PROBE NvapiRange: start (user clicked)");
        TuningProbeResult result;
        if (NvidiaGpu.IsActive() != true)
        {
            result = new TuningProbeResult("NVAPI DeltaRange", "not run", "The dGPU is off (Eco mode). Switch to Standard or Optimized first.");
        }
        else
        {
            _ranges = null;
            var r = await GetRangesAsync().ConfigureAwait(false);
            result = r is null
                ? new TuningProbeResult("NVAPI DeltaRange", "error", "NVAPI didn't answer (see the log).")
                : new TuningProbeResult("NVAPI DeltaRange", $"core {r.DriverCore}, memory {r.DriverMemory}",
                    $"{r.GpuName}: driver P0 core {r.DriverCore}, memory {r.DriverMemory}. Offered: core {r.Core}, memory {r.Memory} " +
                    $"(caps min/max_gpu_core, min/max_gpu_memory). Clock limit: {(r.MaxClockSupported ? "nvidia-smi found" : "nvidia-smi missing")}.");
        }
        Logger.WriteLine($"PROBE NvapiRange: {result.Verdict} | {result.Details}");
        if (result.Verdict is not ("not run" or "error")) AppConfig.Set(ProbeKey, result.Verdict);
        return result;
    }

    public static string? LastProbe => AppConfig.GetString(ProbeKey);

    public string DiagnosticsText()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"dGPU active (WMI): {NvidiaGpu.IsActive() switch { true => "yes", false => "no (not on the bus: Eco, or no NVIDIA GPU)", null => "present but disabled" }}");
        sb.AppendLine($"nvidia-smi: {(File.Exists(NvidiaSmi) ? NvidiaSmi : "missing")}");
        sb.AppendLine($"Range probe: {LastProbe ?? "not run"}");
        sb.AppendLine($"Caps: core {GpuTuning.CoreCap}, memory {GpuTuning.MemoryCap}, clock limit min {GpuTuning.MinClockLimit} MHz");
        sb.AppendLine($"Ranges this session: {(_ranges is { } r ? $"core {r.Core}, memory {r.Memory}" : "not read")}");
        sb.AppendLine($"Applied this session: {_applied?.ToString() ?? "nothing"}{(_deferred ? " (a write is waiting for the dGPU)" : "")}");
        foreach (var mode in Enum.GetValues<PerformanceMode>())
        {
            var p = GpuTuning.Load(mode);
            sb.AppendLine($"  {mode,-9} {p.Clocks}, apply={p.Apply}");
        }
        if (NvidiaGpu.IsActive() == true && NvidiaGpu.GetGpu() is { } gpu)
            sb.AppendLine($"Clock limit read (boost lock): {ReadClockLimit(gpu)}");
        return sb.ToString();
    }
}
