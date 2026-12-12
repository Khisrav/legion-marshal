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
/// Optional auto-switch on AC/battery: remembers the last mode chosen on each power source (G-Helper behaviour);
/// off by default.
/// </summary>
public sealed class PowerModeService
{
    private const string VirtualKey = "virtual_profile";
    private static readonly TimeSpan SetTimeout = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan EventSettle = TimeSpan.FromMilliseconds(400);

    private readonly PowerModeFeature _feature;
    private readonly PowerSourceService _power;
    private readonly FanControlService _fans;
    private readonly SemaphoreSlim _setLock = new(1, 1);
    private volatile int _settingDepth;
    private int _eventSeq;
    private PerformanceMode? _current;
    private PowerModeState? _firmware;

    /// <summary>Raised (thread-pool thread) whenever the mode is known to have changed, by us or by Fn+Q.</summary>
    public event EventHandler<PerformanceMode>? ModeChanged;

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
        power.Changed += async (_, onAc) => await ApplyAutoSwitchAsync(onAc, "power source changed");
        power.Resumed += async (_, _) => await ResyncAfterResumeAsync();
    }

    /// <summary>After LLT's resume handling has settled, read the firmware again so the window shows the truth.</summary>
    private async Task ResyncAfterResumeAsync()
    {
        try
        {
            await Task.Delay(PowerSourceService.SleepTransition + TimeSpan.FromSeconds(1)).ConfigureAwait(false);
            var mode = await GetAsync().ConfigureAwait(false);
            Logger.WriteLine($"After resume: firmware {_firmware}, showing {mode}");
        }
        catch (Exception ex)
        {
            Logger.Error("Resume resync", ex);
        }
    }

    public PerformanceMode? Current => _current;

    /// <summary>The profile running as Custom underneath (approach B), or null.</summary>
    public PerformanceMode? VirtualProfile => ModeMapping.ParseKey(AppConfig.GetString(VirtualKey));

    public bool AutoSwitch => AppConfig.Is(ConfigKeys.AutoModeSwitch);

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

    /// <summary>Turning auto-switch on remembers the current mode for the current power source.</summary>
    public void SetAutoSwitch(bool on)
    {
        AppConfig.Set(ConfigKeys.AutoModeSwitch, on);
        Logger.WriteLine($"Auto-switch mode on AC/battery: {on}");
        if (on && _current is { } mode) Remember(mode, _power.OnAc);
    }

    /// <summary>Called once at startup: applies the remembered mode for the current source if auto-switch is on.</summary>
    public Task ApplyAutoSwitchOnStartupAsync() => ApplyAutoSwitchAsync(_power.OnAc, "startup");

    private async Task ApplyAutoSwitchAsync(bool onAc, string reason)
    {
        try
        {
            if (!AutoSwitch) return;
            var current = _current ?? await GetAsync().ConfigureAwait(false);
            var target = AutoSwitchPolicy.ModeForSource(true, onAc, RememberedFor(true), RememberedFor(false), current);
            if (target is null) return;

            Logger.WriteLine($"Auto-switch ({reason}): {(onAc ? "AC" : "battery")} -> {target}");
            var result = await SetInternalAsync(target.Value, userClicked: false, $"auto-switch ({reason})").ConfigureAwait(false);
            if (result != ModeChangeResult.Ok) Logger.WriteLine($"Auto-switch to {target} not applied: {result}");
        }
        catch (Exception ex)
        {
            Logger.Error("Auto-switch", ex);
        }
    }

    private async Task<ModeChangeResult> SetInternalAsync(PerformanceMode mode, bool userClicked, string origin)
    {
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
        // Only clicks are remembered here; auto-switch applies an already remembered mode, and Fn+Q is handled in OnFirmwareMode.
        if (userClicked && AutoSwitchPolicy.ShouldRemember(AutoSwitch, userClicked, _power.LastChange, DateTime.Now))
            Remember(mode, _power.OnAc);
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
                if (actual == previous) return; // our own write arriving late, or LLT re-applying Custom

                // The firmware left the mode our curve/limits were written for (Fn+Q).
                if (_fans.Applied is { } applied && applied.FirmwareMode != actual) _fans.Forget($"{source}: firmware now {actual}");
                if (actual == PowerModeState.GodMode && AppConfig.Exists(VirtualKey)) AppConfig.Remove(VirtualKey); // Fn+Q into Custom

                if (Map(actual) is not { } mode) return;
                if (Update(mode)) Logger.WriteLine($"Performance mode changed outside the app ({source}, e.g. Fn+Q): {mode}");

                // Fn+Q into a mode with a native-mode curve, or into Custom: write that profile's extras.
                var plan = await _fans.PlanAsync(mode).ConfigureAwait(false);
                if (plan.FirmwareMode == actual && plan.HasExtras && !plan.Virtual)
                {
                    await _fans.SyncLltStoreAsync(plan).ConfigureAwait(false);
                    await _fans.ApplyExtrasAsync(plan, $"{source}").ConfigureAwait(false);
                }

                if (AutoSwitchPolicy.ShouldRemember(AutoSwitch, userClicked: false, _power.LastChange, DateTime.Now))
                    Remember(mode, _power.OnAc);
            }
            catch (Exception ex)
            {
                Logger.Error("Mode event", ex);
            }
        });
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
