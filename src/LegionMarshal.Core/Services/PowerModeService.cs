using LegionMarshal.Core.Automation;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Fans;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Features;
using LenovoLegionToolkit.Lib.Listeners;

namespace LegionMarshal.Core.Services;

/// <summary>
/// Performance modes over LLT's <see cref="PowerModeFeature"/>, kept in sync with Fn+Q through
/// <see cref="PowerModeListener"/> (smart-fan-mode WMI event) and <see cref="ThermalModeListener"/> (thermal-mode event).
/// Phase 2: every switch follows the mode's <see cref="ApplyPlan"/> (fan curve / power limits, native or virtual
/// profile) through <see cref="FanControlService"/>.
/// Remembers the last mode chosen on each power source when that source's rule is "last used"; the automations
/// themselves (power source, games) are in <see cref="AutomationService"/>.
/// </summary>
public sealed class PowerModeService
{
    private const string VirtualKey = "virtual_profile";
    private static readonly TimeSpan SetTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan EventSettle = TimeSpan.FromMilliseconds(400);
    /// <summary>Fn+Q is pressed several times in a row: a custom profile is written only once the mode stays put.</summary>
    private static readonly TimeSpan FnQDebounce = TimeSpan.FromSeconds(1);

    private readonly PowerModeFeature _feature;
    private readonly PowerSourceService _power;
    private readonly FanControlService _fans;
    private readonly SemaphoreSlim _setLock = new(1, 1);
    private volatile int _settingDepth;
    private int _eventSeq;
    private int _setSeq;
    private PerformanceMode? _current;
    private PowerModeState? _firmware;

    /// <summary>Raised (thread-pool thread) whenever the mode is known to have changed, by us or by Fn+Q.</summary>
    public event EventHandler<PerformanceMode>? ModeChanged;

    /// <summary>Raised (thread-pool thread) when the user picked a mode: button, tray menu or Fn+Q. Not for automations.</summary>
    public event EventHandler<PerformanceMode>? UserChose;

    public PowerModeService(PowerModeFeature feature, PowerModeListener powerModeListener,
        ThermalModeListener thermalModeListener, PowerSourceService power, FanControlService fans)
    {
        _feature = feature;
        _power = power;
        _fans = fans;
        _feature.AllowAllPowerModesOnBattery = AppConfig.Is(ConfigKeys.AllowAllModesOnBattery);

        powerModeListener.Changed += (_, e) => OnFirmwareMode(e.State, "smart fan mode event");
        thermalModeListener.Changed += (_, e) =>
        {
            if (ModeMapping.FromThermal(e.State) is { } m) OnFirmwareMode(ModeMapping.ToLenovo(m), "thermal mode event");
        };
    }

    /// <summary>
    /// Called once LLT's own resume handling has settled: puts the active profile back (mode, curve, limits), or shows
    /// the mode the user picked meanwhile.
    /// </summary>
    public async Task RestoreAfterResumeAsync()
    {
        if (await ReadFirmwareAsync().ConfigureAwait(false) is not { } now) return;
        var action = _current is { } active
            ? ResumePolicy.Decide(_firmware, _fans.Applied?.Profile == active, now)
            : ResumeAction.Adopt;
        Logger.WriteLine($"After resume: firmware {now}, was {_firmware?.ToString() ?? "unknown"} ({_current?.ToString() ?? "-"}): {action}");

        switch (action)
        {
            case ResumeAction.Rewrite:
                await ReapplyAsync("resume").ConfigureAwait(false);
                break;
            case ResumeAction.SelectAgain:
                await SetInternalAsync(_current!.Value, userClicked: false, "resume").ConfigureAwait(false);
                break;
            case ResumeAction.Adopt:
                if (_fans.Applied is { } applied && applied.FirmwareMode != now) _fans.Forget($"resume: firmware now {now}");
                await GetAsync().ConfigureAwait(false);
                break;
        }
    }

    /// <summary>
    /// The current mode's ticked curve / limits, at app start. A restart of the app or Windows leaves the firmware mode
    /// but not reliably our values, and the fan safety guard only watches a curve this app has applied.
    /// Writes nothing unless the user ticked an Apply box for this mode.
    /// </summary>
    public async Task ApplyProfileOnStartupAsync()
    {
        if (_current is not { } mode || _fans.Applied?.Profile == mode) return;
        if (!(await _fans.LoadProfileAsync(mode).ConfigureAwait(false)).IsCustomised) return;
        var result = await ReapplyAsync("startup").ConfigureAwait(false);
        if (result != ModeChangeResult.Ok) Logger.WriteLine($"Startup: {mode} fan curve / limits not applied: {result}");
    }

    public PerformanceMode? Current => _current;

    /// <summary>The profile running as Custom underneath (approach B), or null.</summary>
    public PerformanceMode? VirtualProfile => ModeMapping.ParseKey(AppConfig.GetString(VirtualKey));


    public bool AllowAllModesOnBattery => AppConfig.Is(ConfigKeys.AllowAllModesOnBattery);

    public PerformanceMode? RememberedFor(bool onAc) =>
        ModeMapping.ParseKey(AppConfig.GetString(onAc ? ConfigKeys.ModeAc : ConfigKeys.ModeBattery));

    public async Task<IReadOnlyList<PerformanceMode>> GetAvailableAsync()
    {
        var states = await AsyncHelpers.TryAsync("PowerMode.GetAllStates", _feature.GetAllStatesAsync, []).ConfigureAwait(false);
        return states.Select(ModeMapping.FromLenovo).OfType<PerformanceMode>().Distinct().Order().ToList();
    }

    /// <summary>Reads the mode from the firmware (null if it can't be read, e.g. not elevated).</summary>
    public async Task<PerformanceMode?> GetAsync()
    {
        // LLT parks Custom in Balance around sleep; showing that would also drop our virtual profile.
        if (_power.InSleepTransition && _current is not null) return _current;

        var state = await ReadFirmwareAsync().ConfigureAwait(false);
        if (state is null) return null;
        _firmware = state;
        var mode = Map(state.Value);
        if (mode is not null) Update(mode.Value);
        return mode;
    }

    private async Task<PowerModeState?> ReadFirmwareAsync()
    {
        var (ok, state, error) = await AsyncHelpers.TryWithErrorAsync("PowerMode.GetState", _feature.GetStateAsync).ConfigureAwait(false);
        if (ok) return state;
        Logger.WriteLine($"Power mode read failed: {error}");
        return null;
    }

    /// <summary>Firmware Custom shows as the virtual profile if one is running underneath.</summary>
    private PerformanceMode? Map(PowerModeState state)
    {
        if (state == PowerModeState.GodMode && VirtualProfile is { } v) return v;
        if (state != PowerModeState.GodMode && AppConfig.Exists(VirtualKey)) AppConfig.Remove(VirtualKey);
        return ModeMapping.FromLenovo(state);
    }

    /// <summary>User-clicked mode change. Remembered for the current power source when auto-switch is on.</summary>
    public Task<ModeChangeResult> SetAsync(PerformanceMode mode) => SetInternalAsync(mode, userClicked: true, "user");

    /// <summary>Mode change by an automation: not remembered as the user's choice.</summary>
    public Task<ModeChangeResult> SetAutomaticAsync(PerformanceMode mode, string origin) => SetInternalAsync(mode, userClicked: false, origin);

    /// <summary>
    /// The Fans + Power window changed the current profile: write the new plan. Only the extras are written when
    /// the firmware mode stays the same; otherwise (e.g. "Use native mode" toggled) the mode is selected again.
    /// </summary>
    public async Task<ModeChangeResult> ReapplyAsync(string reason)
    {
        if (_current is not { } mode) return ModeChangeResult.Failed;
        var plan = await _fans.PlanAsync(mode).ConfigureAwait(false);
        var firmware = await ReadFirmwareAsync().ConfigureAwait(false);
        if (firmware != plan.FirmwareMode || plan.Virtual != (VirtualProfile == mode))
            return await SetInternalAsync(mode, userClicked: false, reason).ConfigureAwait(false);

        await _setLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await _fans.SyncLltStoreAsync(plan).ConfigureAwait(false);
            return await _fans.ApplyExtrasAsync(plan, reason).ConfigureAwait(false) ? ModeChangeResult.Ok : ModeChangeResult.Failed;
        }
        finally
        {
            _setLock.Release();
        }
    }

    public void SetAllowAllModesOnBattery(bool allow)
    {
        AppConfig.Set(ConfigKeys.AllowAllModesOnBattery, allow);
        _feature.AllowAllPowerModesOnBattery = allow;
        Logger.WriteLine($"Allow all modes on battery: {allow}");
    }

    /// <summary>"Last used" was just chosen for the current power source: start from the current mode.</summary>
    public void RememberCurrent()
    {
        if (_current is { } mode) Remember(mode, _power.OnAc);
    }

    /// <summary>A mode the user picked: tell the automations and remember it if this source's rule is "last used".</summary>
    private void OnUserChoice(PerformanceMode mode, bool userClicked)
    {
        // Right after plugging in or out the firmware changes modes by itself; only a click counts then.
        if (!AutoSwitchPolicy.ShouldRemember(true, userClicked, _power.LastChange, DateTime.Now)) return;
        if (AutomationSettings.Mode(_power.OnAc).LastUsed) Remember(mode, _power.OnAc);
        try { UserChose?.Invoke(this, mode); }
        catch (Exception ex) { Logger.Error("UserChose handler", ex); }
    }

    private async Task<ModeChangeResult> SetInternalAsync(PerformanceMode mode, bool userClicked, string origin)
    {
        Interlocked.Increment(ref _setSeq);
        await _setLock.WaitAsync().ConfigureAwait(false);
        _settingDepth++;
        ApplyPlan plan;
        try
        {
            plan = await _fans.PlanAsync(mode).ConfigureAwait(false);
            var target = plan.FirmwareMode;
            Logger.WriteLine($"Set performance mode {mode} by {origin}: {FanControlService.Describe(plan)}");

            // LLT applies its own God Mode preset as soon as the firmware is in Custom: give it our values first.
            await _fans.SyncLltStoreAsync(plan).ConfigureAwait(false);

            await AsyncHelpers.RunAsync($"SetPowerMode {mode}", () => HardwareWriteLog.WriteAndVerifyAsync(
                "power_mode", target,
                () => _feature.SetStateAsync(target),
                _feature.GetStateAsync,
                s => s == target), SetTimeout).ConfigureAwait(false);

            _firmware = target;
            if (plan.Virtual) AppConfig.Set(VirtualKey, ModeMapping.Key(mode));
            else if (AppConfig.Exists(VirtualKey)) AppConfig.Remove(VirtualKey);

            if (!await _fans.ApplyExtrasAsync(plan, origin).ConfigureAwait(false))
                Logger.WriteLine($"{mode}: some fan/limit writes failed (see HW WRITE lines)");
            _ = _fans.ReassertFanTableAsync("mode change");
        }
        catch (PowerModeUnavailableWithoutACException)
        {
            Logger.WriteLine($"{mode} refused on battery (allow_all_modes_on_battery is off)");
            return ModeChangeResult.NeedsAc;
        }
        catch (InvalidOperationException ex) when (ex.Message.StartsWith("Unsupported power mode", StringComparison.Ordinal))
        {
            return ModeChangeResult.Unsupported;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Set performance mode {mode} failed: {ex.GetType().Name}: {ex.Message}");
            return ModeChangeResult.Failed;
        }
        finally
        {
            _settingDepth--;
            _setLock.Release();
        }

        Update(mode);
        if (userClicked) OnUserChoice(mode, userClicked: true); // Fn+Q is handled in OnFirmwareMode
        return ModeChangeResult.Ok;
    }

    /// <summary>
    /// A mode event from the firmware. Events also fire for our own writes, can arrive late, and LLT's switching-bug
    /// workarounds pass through intermediate modes (Quiet -> Balance -> Performance). So events during our own write
    /// are ignored, and for the rest the firmware is re-read after a short settle delay instead of trusting the value.
    /// </summary>
    private void OnFirmwareMode(PowerModeState eventState, string source)
    {
        if (_settingDepth > 0) return;
        var seq = Interlocked.Increment(ref _eventSeq);

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(EventSettle).ConfigureAwait(false);
                if (seq != Volatile.Read(ref _eventSeq) || _settingDepth > 0) return; // a newer event or our own write wins
                if (_power.InSleepTransition)
                {
                    Logger.WriteLine($"Mode event during sleep/resume ignored ({source}): LLT restores the mode itself");
                    return;
                }

                var actual = await ReadFirmwareAsync().ConfigureAwait(false) ?? eventState;
                var previous = _firmware;
                _firmware = actual;
                if (actual == previous)
                {
                    // Our own write arriving late: LLT has just applied its preset, and with it its own fan table.
                    if (actual == PowerModeState.GodMode) await _fans.ReassertFanTableAsync(source).ConfigureAwait(false);
                    return;
                }

                // The firmware left the mode our curve/limits were written for (Fn+Q).
                if (_fans.Applied is { } applied && applied.FirmwareMode != actual) _fans.Forget($"{source}: firmware now {actual}");
                var left = previous == PowerModeState.GodMode ? VirtualProfile : null;
                if (actual == PowerModeState.GodMode && AppConfig.Exists(VirtualKey)) AppConfig.Remove(VirtualKey); // Fn+Q into Custom

                if (await FollowFnQAsync(left, actual).ConfigureAwait(false)) return;

                if (Map(actual) is not { } mode) return;
                if (Update(mode)) Logger.WriteLine($"Performance mode changed outside the app ({source}, e.g. Fn+Q): {mode}");

                // Fn+Q into a mode with a native-mode curve, or into Custom: write that profile's extras.
                var plan = await _fans.PlanAsync(mode).ConfigureAwait(false);
                if (plan.FirmwareMode == actual && plan.HasExtras && !plan.Virtual)
                {
                    await _fans.SyncLltStoreAsync(plan).ConfigureAwait(false);
                    await _fans.ApplyExtrasAsync(plan, $"{source}").ConfigureAwait(false);
                }

                OnUserChoice(mode, userClicked: false);
            }
            catch (Exception ex)
            {
                Logger.Error("Mode event", ex);
            }
        });
    }

    /// <summary>
    /// Fn+Q into a mode whose custom curve / limits run as a virtual profile (or out of one, see <see cref="FnQPolicy"/>):
    /// the firmware has to be switched once more. Returns false when the firmware mode is already the right one, so the
    /// caller just follows it. Off with fnq_apply = 0, and right after a power source change, when the firmware switches by itself.
    /// </summary>
    private async Task<bool> FollowFnQAsync(PerformanceMode? left, PowerModeState actual)
    {
        if (!AutomationSettings.FnQApply) return false;
        if (!AutoSwitchPolicy.ShouldRemember(true, userClicked: false, _power.LastChange, DateTime.Now)) return false;
        if (FnQPolicy.Target(left, actual) is not { } target) return false;
        if ((await _fans.PlanAsync(target).ConfigureAwait(false)).FirmwareMode == actual) return false;

        var sets = Volatile.Read(ref _setSeq);
        await Task.Delay(FnQDebounce).ConfigureAwait(false);
        if (sets != Volatile.Read(ref _setSeq) || _settingDepth > 0) return true; // a click or an automation came first
        if (await ReadFirmwareAsync().ConfigureAwait(false) != actual) return true; // pressed again: that event decides

        Logger.WriteLine($"Fn+Q: firmware {actual}{(left is { } l ? $", left {l} (running as Custom)" : "")} -> {target}");
        if (await SetInternalAsync(target, userClicked: false, "Fn+Q").ConfigureAwait(false) == ModeChangeResult.Ok)
            OnUserChoice(target, userClicked: true);
        else
            await GetAsync().ConfigureAwait(false);
        return true;
    }

    /// <summary>Stores the mode and raises <see cref="ModeChanged"/> if it differs. Returns true on change.</summary>
    private bool Update(PerformanceMode mode)
    {
        if (_current == mode) return false;
        _current = mode;
        try
        {
            ModeChanged?.Invoke(this, mode);
        }
        catch (Exception ex)
        {
            Logger.Error("ModeChanged handler", ex);
        }
        return true;
    }

    private static void Remember(PerformanceMode mode, bool onAc)
    {
        var key = onAc ? ConfigKeys.ModeAc : ConfigKeys.ModeBattery;
        if (AppConfig.GetString(key) == ModeMapping.Key(mode)) return;
        AppConfig.Set(key, ModeMapping.Key(mode));
        Logger.WriteLine($"Remembered {mode} for {(onAc ? "AC" : "battery")}");
    }
}
