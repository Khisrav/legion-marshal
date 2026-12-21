using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Features.Hybrid;
using LenovoLegionToolkit.Lib.Features.Hybrid.Notify;
using LenovoLegionToolkit.Lib.System;

namespace LegionMarshal.Core.Services;

/// <summary>
/// GPU modes over LLT's <see cref="HybridModeFeature"/>: Eco = iGPU only, Standard = hybrid, Optimized = hybrid auto
/// (dGPU disconnects on battery when idle), Ultimate = dGPU direct (MUX, restart needed).
/// </summary>
public sealed class GpuModeService
{
    private static readonly TimeSpan SetTimeout = TimeSpan.FromSeconds(30);

    private readonly HybridModeFeature _feature;

    /// <summary>Raised when LLT tells the driver the dGPU appeared (true) or went away (false).</summary>
    public event EventHandler<bool>? DgpuNotified;

    /// <summary>Raised (thread-pool thread) after a mode was written, by a click or an automation.</summary>
    public event EventHandler<GpuMode>? ModeWritten;

    private readonly SemaphoreSlim _setLock = new(1, 1);

    public GpuModeService(HybridModeFeature feature, DGPUNotify dgpuNotify)
    {
        _feature = feature;
        dgpuNotify.Notified += (_, available) =>
        {
            Logger.WriteLine($"dGPU {(available ? "connected" : "disconnected")}");
            DgpuNotified?.Invoke(this, available);
        };
    }

    /// <summary>A mode written this session that needs a restart to take effect (Ultimate switches).</summary>
    public GpuMode? PendingAfterRestart { get; private set; }

    public async Task<IReadOnlyList<GpuMode>> GetAvailableAsync()
    {
        var states = await AsyncHelpers.TryAsync("HybridMode.GetAllStates", _feature.GetAllStatesAsync, []).ConfigureAwait(false);
        return states.Select(ModeMapping.FromLenovo).OfType<GpuMode>().Distinct().Order().ToList();
    }

    public async Task<GpuMode?> GetAsync()
    {
        var (ok, state, error) = await AsyncHelpers.TryWithErrorAsync("HybridMode.GetState", _feature.GetStateAsync).ConfigureAwait(false);
        if (ok) return ModeMapping.FromLenovo(state);
        Logger.WriteLine($"GPU mode read failed: {error}");
        return null;
    }

    /// <param name="from">The mode shown before the click (decides whether a restart is needed).</param>
    public async Task<GpuChangeOutcome> SetAsync(GpuMode mode, GpuMode? from)
    {
        GpuChangeOutcome outcome;
        await _setLock.WaitAsync().ConfigureAwait(false);
        try { outcome = await SetCoreAsync(mode, from).ConfigureAwait(false); }
        finally { _setLock.Release(); }

        if (outcome.Result is GpuChangeResult.Ok or GpuChangeResult.RestartRequired)
        {
            try { ModeWritten?.Invoke(this, mode); }
            catch (Exception ex) { Logger.Error("GPU ModeWritten handler", ex); }
        }
        return outcome;
    }

    private async Task<GpuChangeOutcome> SetCoreAsync(GpuMode mode, GpuMode? from)
    {
        var target = ModeMapping.ToLenovo(mode);
        Logger.WriteLine($"Set GPU mode {mode} ({target}), was {from?.ToString() ?? "unknown"}");

        try
        {
            await AsyncHelpers.RunAsync($"SetGpuMode {mode}", () => HardwareWriteLog.WriteAndVerifyAsync(
                "gpu_mode", target,
                () => _feature.SetStateAsync(target),
                _feature.GetStateAsync,
                s => s == target), SetTimeout).ConfigureAwait(false);
        }
        catch (IGPUModeChangeException ex)
        {
            var message = ex.IGPUMode switch
            {
                IGPUModeState.IGPUOnly => "The dGPU is in use right now. It disconnects by itself once no app uses it.",
                IGPUModeState.Auto => "The dGPU is in use or the laptop is on AC. It disconnects on battery once no app uses it.",
                _ => "The firmware didn't confirm the switch. Try again in a few seconds; restart the laptop if the dGPU doesn't respond.",
            };
            Logger.WriteLine($"GPU mode {mode}: firmware reports dGPU busy ({ex.IGPUMode})");
            return new GpuChangeOutcome(GpuChangeResult.DgpuInUse, message);
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Set GPU mode {mode} failed: {ex.GetType().Name}: {ex.Message}");
            return new GpuChangeOutcome(GpuChangeResult.Failed, ex.Message);
        }

        if (from is { } previous && ModeMapping.RequiresRestart(previous, mode))
        {
            PendingAfterRestart = mode;
            return new GpuChangeOutcome(GpuChangeResult.RestartRequired);
        }

        return new GpuChangeOutcome(GpuChangeResult.Ok);
    }

    /// <summary>Restarts Windows now (shutdown /r /t 0). Only ever called after the user said "restart now".</summary>
    public Task RestartAsync()
    {
        Logger.WriteLine("Restarting Windows for the GPU mode change (user confirmed)");
        return Power.RestartAsync();
    }
}
