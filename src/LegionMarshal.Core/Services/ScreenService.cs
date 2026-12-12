using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.Features.OverDrive;

namespace LegionMarshal.Core.Services;

/// <summary>
/// Built-in panel: refresh rate (<see cref="RefreshRateFeature"/>), Overdrive (<see cref="OverDriveFeature"/>) and
/// G-Helper's screen Auto (max rate on AC, 60 Hz on battery; config screen_auto, off by default).
/// </summary>
public sealed class ScreenService
{
    private readonly RefreshRateFeature _refreshRate;
    private readonly OverDriveFeature _overDrive;
    private readonly PowerSourceService _power;

    /// <summary>Raised (thread-pool thread) after the service changed the screen by itself (Auto on a power-source change).</summary>
    public event EventHandler? Changed;

    public ScreenService(RefreshRateFeature refreshRate, OverDriveFeature overDrive, PowerSourceService power)
    {
        _refreshRate = refreshRate;
        _overDrive = overDrive;
        _power = power;
        power.Changed += async (_, onAc) => await ApplyAutoAsync(onAc, "power source changed");
    }

    public bool Auto => AppConfig.Is(ConfigKeys.ScreenAuto);

    public async Task<ScreenState> GetAsync(bool withOverdrive)
    {
        var all = await AsyncHelpers.TryAsync("RefreshRate.GetAllStates", _refreshRate.GetAllStatesAsync, []).ConfigureAwait(false);
        var current = await AsyncHelpers.TryAsync("RefreshRate.GetState", _refreshRate.GetStateAsync, default).ConfigureAwait(false);

        bool? overdrive = null;
        if (withOverdrive)
        {
            var (ok, state, _) = await AsyncHelpers.TryWithErrorAsync("OverDrive.GetState", _overDrive.GetStateAsync).ConfigureAwait(false);
            if (ok) overdrive = state == OverDriveState.On;
        }

        return new ScreenState(current.Frequency, all.Select(r => r.Frequency).Distinct().Order().ToList(), Auto, overdrive);
    }

    /// <summary>A manual rate click: turns Auto off, like G-Helper.</summary>
    public async Task<bool> SetRefreshAsync(int hz)
    {
        if (Auto)
        {
            AppConfig.Set(ConfigKeys.ScreenAuto, false);
            Logger.WriteLine("Screen Auto off (manual refresh rate)");
        }
        return await WriteRefreshAsync(hz, "user").ConfigureAwait(false);
    }

    public async Task SetAutoAsync()
    {
        AppConfig.Set(ConfigKeys.ScreenAuto, true);
        Logger.WriteLine("Screen Auto on");
        await ApplyAutoAsync(_power.OnAc, "Auto selected").ConfigureAwait(false);
    }

    /// <summary>Called at startup and on power-source changes. Does nothing unless the user turned Auto on.</summary>
    public async Task ApplyAutoAsync(bool onAc, string reason)
    {
        try
        {
            if (!Auto) return;
            var state = await GetAsync(withOverdrive: false).ConfigureAwait(false);
            var target = AutoSwitchPolicy.RefreshForSource(true, onAc, state.AvailableHz, state.CurrentHz);
            if (target is null) return;

            Logger.WriteLine($"Screen Auto ({reason}): {(onAc ? "AC" : "battery")} -> {target} Hz");
            if (await WriteRefreshAsync(target.Value, $"Auto ({reason})").ConfigureAwait(false))
                Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Logger.Error("Screen Auto", ex);
        }
    }

    public async Task<bool> SetOverdriveAsync(bool on)
    {
        var target = on ? OverDriveState.On : OverDriveState.Off;
        try
        {
            // Phase 1 test: wrote On, read Off at once. Read again after a pause to tell "slow" from "refused".
            var read = await AsyncHelpers.RunAsync($"SetOverdrive {target}", () => HardwareWriteLog.WriteAndVerifyAsync(
                "overdrive", target,
                () => _overDrive.SetStateAsync(target),
                async () =>
                {
                    var s = await _overDrive.GetStateAsync().ConfigureAwait(false);
                    if (s == target) return s;
                    await Task.Delay(1500).ConfigureAwait(false);
                    return await _overDrive.GetStateAsync().ConfigureAwait(false);
                },
                s => s == target), TimeSpan.FromSeconds(12)).ConfigureAwait(false);
            if (read != target)
                Logger.WriteLine($"Overdrive still reads {read} 1.5 s after writing {target}: the panel/firmware does not take it in this state");
            return read == target;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Set Overdrive {target} failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private async Task<bool> WriteRefreshAsync(int hz, string origin)
    {
        try
        {
            Logger.WriteLine($"Set refresh rate {hz} Hz by {origin}");
            await AsyncHelpers.RunAsync($"SetRefreshRate {hz}", () => HardwareWriteLog.WriteAndVerifyAsync(
                "refresh_rate", $"{hz}Hz",
                () => _refreshRate.SetStateAsync(new RefreshRate(hz)),
                async () => (await _refreshRate.GetStateAsync().ConfigureAwait(false)).Frequency,
                f => f == hz), TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Set refresh rate {hz} Hz failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }
}
