using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LegionMarshal.Core.Util;
using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Controllers;
using LenovoLegionToolkit.Lib.Listeners;
using Microsoft.Win32;

namespace LegionMarshal.Core.Lighting;

/// <summary>
/// Keyboard lighting (Phase 5): effect, colour, speed, brightness, and the light off on battery or while asleep.
/// The keyboard stores effects itself, so nothing is written at start; only a user change or one of the two "off"
/// options (both off by default) writes. White keyboards stay with the Extra window's toggle.
/// </summary>
public sealed class LightingService
{
    private const string OffBatteryKey = "kb_off_battery";
    private const string OffSleepKey = "kb_off_sleep";
    private const string ColorKey = "kb_color";
    /// <summary>Last profile seen with an effect: where to go when an effect is picked in the "off" profile.</summary>
    private const string LitProfileKey = "kb_lit_profile";
    private const int DefaultLitProfile = 5; // a static colour on the 16IAX10
    /// <summary>Brightness taken away by blanking. In config.json, so a crash or restart can't leave the keyboard dark.</summary>
    private const string SavedKey = "kb_saved_brightness";

    private readonly SpectrumKeyboardBacklightController _spectrum;
    private readonly RGBKeyboardBacklightController _fourZone;
    private readonly PowerSourceService _power;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private ILightingBackend? _backend;
    private volatile bool _started;
    private volatile bool _asleep;
    private volatile bool _userOverride;
    private long _lastWrite;

    /// <summary>Raised on a thread-pool thread after any change: ours, Fn+Space, blanking.</summary>
    public event EventHandler? Changed;

    public LightingKind Kind => _backend?.Kind ?? LightingKind.None;

    /// <summary>Last state read, or null.</summary>
    public LightingState? Last { get; private set; }

    public LightingService(SpectrumKeyboardBacklightController spectrum, RGBKeyboardBacklightController fourZone,
        PowerSourceService power, SpecialKeyListener keys)
    {
        _spectrum = spectrum;
        _fourZone = fourZone;
        _power = power;

        keys.Changed += (_, e) => OnKey(e.SpecialKey);
        power.Changed += (_, _) =>
        {
            _userOverride = false;
            _ = BlankOrRestoreAsync("power source changed");
        };
        power.Suspending += (_, _) =>
        {
            if (!_started || !OffAsleep) return;
            _asleep = true;
            // Windows gives a few seconds before the machine sleeps; don't hold it up longer than this.
            Task.Run(() => BlankOrRestoreAsync("going to sleep")).Wait(TimeSpan.FromMilliseconds(800));
        };
        // Both: Windows reports the resume at once, LLT's listener is the fallback. The second call finds nothing to do.
        SystemEvents.PowerModeChanged += (_, e) =>
        {
            if (e.Mode == PowerModes.Resume) OnAwake();
        };
        power.Resumed += (_, _) => OnAwake();
    }

    public bool OffOnBattery => AppConfig.Is(OffBatteryKey);

    public bool OffAsleep => AppConfig.Is(OffSleepKey);

    /// <summary>The light is off because of one of the two options, not because the user turned it off.</summary>
    public bool Blanked => Saved is not null;

    private static int? Saved => AppConfig.Exists(SavedKey) ? AppConfig.Get(SavedKey) : null;

    private static Color RememberedColor => LightingRules.ParseHex(AppConfig.GetString(ColorKey)) ?? Color.White;

    /// <summary>Finds the keyboard type and reads its state. Read-only. Repeated calls keep the first result.</summary>
    public async Task<LightingKind> DetectAsync()
    {
        if (_backend is not null) return Kind;
        _backend = await AsyncHelpers.TryAsync<ILightingBackend?>("Lighting.Detect", async () =>
        {
            if (await _spectrum.IsSupportedAsync().ConfigureAwait(false)) return await SpectrumBackend.CreateAsync(_spectrum).ConfigureAwait(false);
            return await _fourZone.IsSupportedAsync().ConfigureAwait(false) ? new FourZoneBackend(_fourZone) : null;
        }, null).ConfigureAwait(false);
        Logger.WriteLine($"Keyboard lighting: {Kind}");
        return Kind;
    }

    /// <summary>Called once at startup. Writes only if the light is to be off now, or was left off by an earlier run.</summary>
    public async Task StartAsync()
    {
        if (await DetectAsync().ConfigureAwait(false) == LightingKind.None) return;
        _started = true;
        await BlankOrRestoreAsync("startup").ConfigureAwait(false);
    }

    /// <summary>At Quit: nobody would turn the light on again when the charger is plugged in.</summary>
    public void Shutdown()
    {
        if (!_started) return;
        _started = false;
        if (Saved is not null) Task.Run(() => BlankAsync(wantOff: false, "quit")).Wait(TimeSpan.FromSeconds(2));
    }

    public async Task<LightingState?> GetAsync()
    {
        if (_backend is not { } backend) return null;
        await _lock.WaitAsync().ConfigureAwait(false);
        try { return await ReadAsync(backend).ConfigureAwait(false); }
        finally { _lock.Release(); }
    }

    // ------------------------------------------------------------------------------------------ user changes

    public Task<bool> SetEffectAsync(LightingEffect effect) => ChangeAsync(s => s with { Effect = effect });

    /// <summary>Picking a colour while an effect without one runs changes nothing visible, so that goes to Static.</summary>
    public Task<bool> SetColorAsync(Color color)
    {
        AppConfig.Set(ColorKey, LightingRules.ToHex(color));
        return ChangeAsync(s => s with
        {
            Color = color,
            Effect = s.Effect is { } e && LightingRules.HasColor(e, Kind) ? e : LightingEffect.Static,
        });
    }

    public Task<bool> SetRandomAsync(bool random) => ChangeAsync(s => s with { Color = random ? null : RememberedColor });

    public Task<bool> SetSpeedAsync(int speed) => ChangeAsync(s => s with { Speed = speed });

    public Task<bool> SetDirectionAsync(LightingDirection direction) => ChangeAsync(s => s with { Direction = direction });

    public Task<bool> SetBrightnessAsync(int brightness) => WriteAsync("brightness", async backend =>
    {
        UserTookOver();
        await WriteBrightnessAsync(backend, brightness).ConfigureAwait(false);
    });

    public Task<bool> SetProfileAsync(int profile) => WriteAsync("profile", backend => HardwareWriteLog.WriteAndVerifyAsync(
        "keyboard.profile", profile,
        () => backend.SetProfileAsync(profile),
        async () => (await backend.GetAsync().ConfigureAwait(false)).Profile,
        p => p == profile));

    public async Task SetOffOnBatteryAsync(bool on)
    {
        AppConfig.Set(OffBatteryKey, on);
        Logger.WriteLine($"Keyboard light off on battery: {on}");
        _userOverride = false;
        await BlankOrRestoreAsync("option changed").ConfigureAwait(false);
    }

    public void SetOffAsleep(bool on)
    {
        AppConfig.Set(OffSleepKey, on);
        Logger.WriteLine($"Keyboard light off while asleep: {on}");
    }

    private Task<bool> ChangeAsync(Func<LightingSettings, LightingSettings> change) => WriteAsync("effect", async backend =>
    {
        var before = await backend.GetAsync().ConfigureAwait(false);
        if (before is { Empty: true, Profile: not null } && backend.Kind == LightingKind.SpectrumZones)
        {
            // The "off" step of the Fn+Space cycle: writing an effect here would take "off" away from the user.
            var lit = Math.Clamp(AppConfig.Get(LitProfileKey, DefaultLitProfile), 1, 5);
            Logger.WriteLine($"Keyboard profile {before.Profile} is off: switching to profile {lit} first");
            await backend.SetProfileAsync(lit).ConfigureAwait(false);
            before = await backend.GetAsync().ConfigureAwait(false);
            if (before.Profile != lit) throw new InvalidOperationException($"Profile {lit} not taken (still {before.Profile})");
        }
        // Going to an effect without a colour (rainbow) and back must not lose the colour.
        if (before.Settings.Color is { } color && !AppConfig.Exists(ColorKey)) AppConfig.Set(ColorKey, LightingRules.ToHex(color));
        var target = LightingRules.Normalize(change(before.Settings), backend.Kind, RememberedColor);

        await HardwareWriteLog.WriteAndVerifyAsync(
            $"keyboard.effect{(before.Profile is { } p ? $" (profile {p})" : "")}", Describe(target),
            () => backend.SetEffectAsync(target),
            async () => (await backend.GetAsync().ConfigureAwait(false)).Settings,
            read => LightingRules.Matches(target, read, backend.Kind)).ConfigureAwait(false);
    });

    private async Task<bool> WriteAsync(string what, Func<ILightingBackend, Task> write)
    {
        if (_backend is not { } backend) return false;
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            Interlocked.Exchange(ref _lastWrite, Environment.TickCount64);
            await AsyncHelpers.RunAsync($"Lighting.Set {what}", () => write(backend)).ConfigureAwait(false);
            await ReadAsync(backend).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Keyboard {what} failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
        finally
        {
            Interlocked.Exchange(ref _lastWrite, Environment.TickCount64);
            _lock.Release();
            RaiseChanged();
        }
    }

    // ------------------------------------------------------------------------------------------ off on battery / asleep

    private void OnAwake()
    {
        if (!_asleep) return;
        _asleep = false;
        _ = Task.Run(async () =>
        {
            // The USB keyboard controller may need a moment to come back.
            foreach (var delay in new[] { 0, 1, 3, 6 })
            {
                await Task.Delay(TimeSpan.FromSeconds(delay)).ConfigureAwait(false);
                if (_asleep || await BlankOrRestoreAsync("resume").ConfigureAwait(false)) return;
            }
        });
    }

    private Task<bool> BlankOrRestoreAsync(string reason)
    {
        if (!_started) return Task.FromResult(true);
        var off = BlankingPolicy.WantOff(OffOnBattery, _power.OnAc, OffAsleep, _asleep, _userOverride);
        return !off && Saved is null ? Task.FromResult(true) : BlankAsync(off, reason);
    }

    private async Task<bool> BlankAsync(bool wantOff, string reason)
    {
        if (_backend is not { } backend) return true;
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            var current = await AsyncHelpers.RunAsync("Lighting.GetBrightness", backend.GetBrightnessAsync).ConfigureAwait(false);
            var (write, saved) = BlankingPolicy.Decide(wantOff, Saved, current);
            if (saved is { } keep) AppConfig.Set(SavedKey, keep); // before the write: it must survive a crash
            if (write is { } value)
            {
                Logger.WriteLine($"Keyboard light ({reason}): {current} -> {value}");
                Interlocked.Exchange(ref _lastWrite, Environment.TickCount64);
                await AsyncHelpers.RunAsync("Lighting.SetBrightness", () => WriteBrightnessAsync(backend, value)).ConfigureAwait(false);
                Interlocked.Exchange(ref _lastWrite, Environment.TickCount64);
            }
            if (saved is null) AppConfig.Remove(SavedKey);
            if (Last is { } last) Last = last with { Brightness = write ?? current };
            return true;
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Keyboard light ({reason}) failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
        finally
        {
            _lock.Release();
            RaiseChanged();
        }
    }

    /// <summary>The user set a brightness: that one stays, nothing is given back later.</summary>
    private void UserTookOver()
    {
        if (Saved is null) return;
        AppConfig.Remove(SavedKey);
        _userOverride = true;
    }

    private void OnKey(SpecialKey key)
    {
        if (!_started) return;
        var brightness = key is SpecialKey.SpectrumBacklightOff or SpecialKey.SpectrumBacklight1
            or SpecialKey.SpectrumBacklight2 or SpecialKey.SpectrumBacklight3;
        if (!brightness && key is not (>= SpecialKey.SpectrumPreset1 and <= SpecialKey.SpectrumPreset6)) return;

        // In case the firmware also reports our own brightness writes as key events.
        if (brightness && !_asleep && Environment.TickCount64 - Interlocked.Read(ref _lastWrite) > 1500) UserTookOver();
        _ = Task.Run(async () =>
        {
            await Task.Delay(150).ConfigureAwait(false);
            await GetAsync().ConfigureAwait(false);
            RaiseChanged();
        });
    }

    // ------------------------------------------------------------------------------------------ plumbing

    private static Task<int> WriteBrightnessAsync(ILightingBackend backend, int brightness) => HardwareWriteLog.WriteAndVerifyAsync(
        "keyboard.brightness", brightness,
        () => backend.SetBrightnessAsync(brightness),
        backend.GetBrightnessAsync,
        b => b == brightness);

    private async Task<LightingState?> ReadAsync(ILightingBackend backend)
    {
        var state = await AsyncHelpers.TryAsync<LightingState?>("Lighting.Get", async () => await backend.GetAsync().ConfigureAwait(false), null).ConfigureAwait(false);
        if (state is null) return null;
        Last = state;
        if (state is { Empty: false, Profile: { } profile } && AppConfig.Get(LitProfileKey) != profile) AppConfig.Set(LitProfileKey, profile);
        return state;
    }

    private void RaiseChanged()
    {
        try { Changed?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { Logger.Error("Lighting handler", ex); }
    }

    private static string Describe(LightingSettings s) =>
        $"{s.Effect?.ToString() ?? "none/other"} color={(s.Color is { } c ? LightingRules.ToHex(c) : "none/random")} speed={s.Speed} dir={s.Direction}";

    /// <summary>Read-only.</summary>
    public async Task<string> DiagnosticsTextAsync()
    {
        await DetectAsync().ConfigureAwait(false);
        var state = await GetAsync().ConfigureAwait(false);
        return $"Lighting: {Kind}, " + (state is null
                   ? "no state"
                   : $"profile={state.Profile?.ToString() ?? "-"}, brightness={state.Brightness}/{LightingRules.MaxBrightness(Kind)}, {Describe(state.Settings)}") +
               Environment.NewLine +
               $"Off on battery: {OffOnBattery}, off while asleep: {OffAsleep}, brightness to give back: {Saved?.ToString() ?? "-"}" + Environment.NewLine;
    }
}
