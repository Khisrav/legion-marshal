using LegionMarshal.Core.Automation;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.Features.OverDrive;

namespace LegionMarshal.Core.Services;

/// <summary>
/// Built-in panel: refresh rate (<see cref="RefreshRateFeature"/>), Overdrive (<see cref="OverDriveFeature"/>) and
/// screen Auto (config screen_auto, off by default): one rate per power source, by default G-Helper's max on AC and
/// 60 Hz on battery. <see cref="AutomationService"/> decides when it runs.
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
    }

    public void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);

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

    /// <summary>The Auto button. With both rules on "Don't change" Auto would do nothing, so it starts from the defaults again.</summary>
    public async Task SetAutoAsync()
    {
        if (AutomationSettings.Refresh(true) == RefreshRule.None && AutomationSettings.Refresh(false) == RefreshRule.None)
        {
            AutomationSettings.SetRefresh(true, RefreshRule.Default(true));
            AutomationSettings.SetRefresh(false, RefreshRule.Default(false));
        }
        SetAuto(true);
        await ApplyAutoAsync(_power.OnAc, "Auto selected").ConfigureAwait(false);
    }

    internal void SetAuto(bool on)
    {
        if (Auto == on) return;
        AppConfig.Set(ConfigKeys.ScreenAuto, on);
        Logger.WriteLine($"Screen Auto {(on ? "on" : "off")}");
    }

    /// <summary>Applies the rate for the power source. Does nothing unless the user turned Auto on.</summary>
    public async Task ApplyAutoAsync(bool onAc, string reason)
    {
        try
        {
            if (!Auto) return;
            var state = await GetAsync(withOverdrive: false).ConfigureAwait(false);
            var target = RefreshRule.Resolve(AutomationSettings.Refresh(onAc), state.AvailableHz, state.CurrentHz);
            if (target is null) return;

            Logger.WriteLine($"Screen Auto ({reason}): {(onAc ? "AC" : "battery")} -> {target} Hz");
            if (await WriteRefreshAsync(target.Value, $"Auto ({reason})").ConfigureAwait(false)) RaiseChanged();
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
