using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LenovoLegionToolkit.Lib;
using Microsoft.Win32;

namespace LegionMarshal.Core.Automation;

/// <summary>
/// Phase 4: the one place that reacts to the power source, sleep, monitors and games. Events are debounced and handled
/// one at a time, in the order mode, GPU, screen, so two causes at once (docking = AC + monitor) can't interleave.
/// The services do the writes, each with read-back. Undervolt, GPU clocks and limits re-verify themselves after
/// resume and on AC changes (Phase 2 / 3). Nothing happens until <see cref="StartAsync"/> and unless a rule is set.
/// </summary>
public sealed class AutomationService
{
    private static readonly TimeSpan SourceDebounce = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan DisplayDebounce = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan ResumeSettle = PowerSourceService.SleepTransition + TimeSpan.FromSeconds(1);

    private readonly PowerModeService _modes;
    private readonly GpuModeService _gpu;
    private readonly ScreenService _screen;
    private readonly PowerSourceService _power;
    private readonly SemaphoreSlim _pass = new(1, 1);
    private readonly ModeAutomation _auto = new();

    private volatile bool _started;
    private int _sourceSeq, _displaySeq, _resumeSeq;
    private string _monitors = "";

    public GameDetectionService Games { get; }

    public PerformanceMode? GameMode => _auto.GameMode;

    public AutomationService(PowerModeService modes, GpuModeService gpu, ScreenService screen, PowerSourceService power, GameDetectionService games)
    {
        _modes = modes;
        _gpu = gpu;
        _screen = screen;
        _power = power;
        Games = games;

        power.Changed += (_, _) => Debounced(ref _sourceSeq, () => _sourceSeq, SourceDebounce, "Power source automation", OnSourceAsync);
        power.Resumed += (_, _) => Debounced(ref _resumeSeq, () => _resumeSeq, ResumeSettle, "Resume automation", OnResumeAsync);
        SystemEvents.DisplaySettingsChanged += (_, _) => Debounced(ref _displaySeq, () => _displaySeq, DisplayDebounce, "Display automation", OnDisplayAsync);
        games.Changed += async (_, running) => await RunAsync("Game automation", () => OnGameAsync(running)).ConfigureAwait(false);
        modes.UserChose += (_, mode) =>
        {
            lock (_auto) _auto.UserChose(mode);
        };
    }

    /// <summary>Called once at startup, after the current modes are known.</summary>
    public async Task StartAsync()
    {
        _monitors = Monitors();
        _started = true;
        await RunAsync("Startup automation", async () =>
        {
            await ApplyModeAsync("startup").ConfigureAwait(false);
            await _modes.ApplyProfileOnStartupAsync().ConfigureAwait(false);
            await ApplyGpuAsync("startup").ConfigureAwait(false);
            await _screen.ApplyAutoAsync(_power.OnAc, "startup").ConfigureAwait(false);
        }).ConfigureAwait(false);
        await Games.SetListeningAsync(AutomationSettings.WantsGames).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------------------------------ settings

    /// <summary>Changing the rule for the current power source takes effect at once; the other one waits for its turn.</summary>
    public async Task SetModeRuleAsync(bool onAc, ModeRule rule)
    {
        AutomationSettings.SetMode(onAc, rule);
        Logger.WriteLine($"Automation: mode on {Name(onAc)} = {rule.Serialize()}");
        if (onAc != _power.OnAc) return;
        if (rule.LastUsed) _modes.RememberCurrent();
        else await RunAsync("Mode rule", () => ApplyModeAsync("rule changed")).ConfigureAwait(false);
    }

    public async Task SetGpuRuleAsync(bool onAc, GpuMode? mode)
    {
        AutomationSettings.SetGpu(onAc, mode);
        Logger.WriteLine($"Automation: GPU mode on {Name(onAc)} = {mode?.ToString() ?? "none"}");
        if (onAc == _power.OnAc) await RunAsync("GPU rule", () => ApplyGpuAsync("rule changed")).ConfigureAwait(false);
    }

    public async Task SetRefreshRuleAsync(bool onAc, string rule)
    {
        // Auto was off, so the other source showed "Don't change": keep it that way instead of waking its old rule.
        if (!_screen.Auto) AutomationSettings.SetRefresh(!onAc, RefreshRule.None);
        AutomationSettings.SetRefresh(onAc, rule);
        Logger.WriteLine($"Automation: refresh rate on {Name(onAc)} = {rule}");
        _screen.SetAuto(AutomationSettings.Refresh(true) != RefreshRule.None || AutomationSettings.Refresh(false) != RefreshRule.None);
        if (onAc == _power.OnAc) await RunAsync("Screen rule", () => _screen.ApplyAutoAsync(onAc, "rule changed")).ConfigureAwait(false);
        _screen.RaiseChanged();
    }

    public async Task SetGameRuleAsync(bool onAc, PerformanceMode? mode)
    {
        AutomationSettings.SetGame(onAc, mode);
        Logger.WriteLine($"Automation: mode in games on {Name(onAc)} = {mode?.ToString() ?? "none"}");
        await Games.SetListeningAsync(AutomationSettings.WantsGames).ConfigureAwait(false);
        if (onAc == _power.OnAc && Games.Running) await RunAsync("Game rule", () => ApplyModeAsync("rule changed")).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------------------------------ events

    private async Task OnSourceAsync()
    {
        await ApplyModeAsync("power source changed").ConfigureAwait(false);
        await ApplyGpuAsync("power source changed").ConfigureAwait(false);
        await _screen.ApplyAutoAsync(_power.OnAc, "power source changed").ConfigureAwait(false);
    }

    private async Task OnResumeAsync()
    {
        await _modes.RestoreAfterResumeAsync().ConfigureAwait(false);
        await ApplyGpuAsync("resume").ConfigureAwait(false);
        await _screen.ApplyAutoAsync(_power.OnAc, "resume").ConfigureAwait(false);
    }

    /// <summary>
    /// Windows can reset the panel's rate when a monitor comes or goes. A rate change with the same monitors is left
    /// alone: that is our own write, or the user in Windows' display settings.
    /// </summary>
    private async Task OnDisplayAsync()
    {
        var now = Monitors();
        if (now != _monitors)
        {
            Logger.WriteLine($"Monitors changed: {_monitors} -> {now}");
            _monitors = now;
            await _screen.ApplyAutoAsync(_power.OnAc, "monitors changed").ConfigureAwait(false);
        }
        _screen.RaiseChanged();
    }

    private async Task OnGameAsync(bool running)
    {
        var onAc = _power.OnAc;
        PerformanceMode? target;
        lock (_auto)
        {
            target = running
                ? _auto.GameStarted(AutomationSettings.Game(onAc), _modes.Current)
                : _auto.GameStopped(_modes.Current);
        }
        await SelectAsync(target, running ? "game started" : "game ended").ConfigureAwait(false);
    }

    // ------------------------------------------------------------------------------------------ actions

    private Task ApplyModeAsync(string reason)
    {
        var onAc = _power.OnAc;
        PerformanceMode? target;
        lock (_auto)
        {
            target = _auto.SourceChanged(AutomationSettings.Game(onAc), AutomationSettings.Mode(onAc).Resolve(_modes.RememberedFor(onAc)), _modes.Current);
        }
        return SelectAsync(target, $"{reason}, {Name(onAc)}");
    }

    private async Task SelectAsync(PerformanceMode? target, string reason)
    {
        if (target is not { } mode) return;
        var result = await _modes.SetAutomaticAsync(mode, $"automation ({reason})").ConfigureAwait(false);
        if (result != ModeChangeResult.Ok) Logger.WriteLine($"Automation: {mode} not applied: {result}");
    }

    private async Task ApplyGpuAsync(string reason)
    {
        if (AutomationSettings.Gpu(_power.OnAc) is not { } rule) return;
        var current = await _gpu.GetAsync().ConfigureAwait(false);
        if (GpuRule.Resolve(rule, current) is not { } target) return;
        Logger.WriteLine($"Automation ({reason}): GPU mode {current} -> {target}");
        var outcome = await _gpu.SetAsync(target, current).ConfigureAwait(false);
        if (outcome.Result != GpuChangeResult.Ok) Logger.WriteLine($"Automation: GPU mode {target}: {outcome.Result} {outcome.Message}");
    }

    // ------------------------------------------------------------------------------------------ plumbing

    /// <summary>Runs <paramref name="action"/> once the event has been quiet for <paramref name="delay"/>.</summary>
    private void Debounced(ref int counter, Func<int> latest, TimeSpan delay, string name, Func<Task> action)
    {
        var seq = Interlocked.Increment(ref counter);
        if (!_started) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(delay).ConfigureAwait(false);
            if (seq == latest()) await RunAsync(name, action).ConfigureAwait(false);
        });
    }

    private async Task RunAsync(string name, Func<Task> action)
    {
        if (!_started) return;
        await _pass.WaitAsync().ConfigureAwait(false);
        try
        {
            // LLT switches modes by itself around sleep. Wait it out; the check expires on its own.
            while (_power.InSleepTransition) await Task.Delay(500).ConfigureAwait(false);
            await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.Error(name, ex);
        }
        finally
        {
            _pass.Release();
        }
    }

    private static string Monitors() => string.Join(", ", Screen.AllScreens.Select(s => s.DeviceName.Replace(@"\\.\", "") + (s.Primary ? "*" : "")).Order());

    private static string Name(bool onAc) => onAc ? "AC" : "battery";

    public string DiagnosticsText()
    {
        var lines = new List<string>();
        foreach (var onAc in new[] { true, false })
        {
            lines.Add($"{Name(onAc),-7}: mode={AutomationSettings.Mode(onAc).Serialize()} (last used {_modes.RememberedFor(onAc)?.ToString() ?? "-"}), " +
                      $"GPU={AutomationSettings.Gpu(onAc)?.ToString() ?? "none"}, screen={(_screen.Auto ? AutomationSettings.Refresh(onAc) : "off")}, " +
                      $"in games={AutomationSettings.Game(onAc)?.ToString() ?? "none"}");
        }
        lines.Add($"Fn+Q applies custom fans / limits: {AutomationSettings.FnQApply}");
        lines.Add($"Game detection: {(Games.Listening ? "on" : "off")}, running={Games.Running}, game mode in force={_auto.GameMode?.ToString() ?? "-"}");
        lines.Add($"Monitors: {Monitors()}");
        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }
}
