using LenovoLegionToolkit.Lib;
using LenovoLegionToolkit.Lib.Controllers;

namespace LegionMarshal.Core.Lighting;

internal interface ILightingBackend
{
    LightingKind Kind { get; }
    Task<LightingState> GetAsync();
    Task<int> GetBrightnessAsync();
    Task SetBrightnessAsync(int brightness);
    Task SetEffectAsync(LightingSettings settings);
    Task SetProfileAsync(int profile);
}

/// <summary>
/// Spectrum keyboards. An effect is written into the current firmware profile, replacing what was there.
/// The keyboard answers slowly: a read right after a request can return the answer to the previous one (seen on the
/// 16IAX10, 2026-12-22), so every read here is repeated until it is known to be the right answer.
/// </summary>
internal sealed class SpectrumBackend(SpectrumKeyboardBacklightController controller, LightingKind kind) : ILightingBackend
{
    /// <summary>Codes from here on are chassis lights (logo, vents, front bar), not keys.</summary>
    private const ushort FirstChassisCode = 0x1F4;

    private ushort[]? _lights;

    public LightingKind Kind => kind;

    public static async Task<SpectrumBackend> CreateAsync(SpectrumKeyboardBacklightController controller)
    {
        var (_, layout, _) = await controller.GetKeyboardLayoutAsync().ConfigureAwait(false);
        return new SpectrumBackend(controller, layout == KeyboardLayout.Keyboard24Zone ? LightingKind.SpectrumZones : LightingKind.SpectrumPerKey);
    }

    public async Task<LightingState> GetAsync()
    {
        var profile = await GetProfileAsync().ConfigureAwait(false);
        var effects = await ReadEffectsAsync(controller, profile).ConfigureAwait(false);
        var brightness = await GetBrightnessAsync().ConfigureAwait(false);
        return new LightingState(SpectrumMap.FromEffects(effects), brightness, profile, Empty: effects.Length == 0);
    }

    public Task<int> GetBrightnessAsync() => ReadStableAsync(controller.GetBrightnessAsync, 0, 9);

    public Task SetBrightnessAsync(int brightness) => controller.SetBrightnessAsync(brightness);

    public Task SetProfileAsync(int profile) => controller.SetProfileAsync(profile);

    public async Task SetEffectAsync(LightingSettings settings)
    {
        var profile = await GetProfileAsync().ConfigureAwait(false);
        var effect = SpectrumMap.ToEffect(settings, _lights ??= await GetLightsAsync().ConfigureAwait(false));
        await controller.SetProfileDescriptionAsync(profile, [effect]).ConfigureAwait(false);
    }

    private Task<int> GetProfileAsync() => ReadStableAsync(controller.GetProfileAsync, 0, 6);

    /// <summary>
    /// Zones are codes 01..18 hex, as in the 16IAX10's factory profiles (LLT's own zone list misses 15). The keyboard's
    /// "current colours" report is no source: it follows the last profile asked for and holds leftovers in between.
    /// </summary>
    private async Task<ushort[]> GetLightsAsync()
    {
        if (kind == LightingKind.SpectrumZones) return ZoneCodes;
        var (_, _, codes) = await controller.GetKeyboardLayoutAsync().ConfigureAwait(false);
        return codes.Count > 0 ? [.. codes.Order()] : throw new InvalidOperationException("The keyboard reports no lights");
    }

    internal static readonly ushort[] ZoneCodes = [.. Enumerable.Range(1, 24).Select(i => (ushort)i)];

    /// <summary>Effects of one profile, repeated until the answer names that profile.</summary>
    public static async Task<SpectrumKeyboardBacklightEffect[]> ReadEffectsAsync(SpectrumKeyboardBacklightController controller, int profile)
    {
        var last = -1;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            if (attempt > 0) await Task.Delay(40).ConfigureAwait(false);
            var (reported, effects) = await controller.GetProfileDescriptionAsync(profile).ConfigureAwait(false);
            // An answer without effects can also be the leftover of a shorter request: ask once more before believing it.
            if (reported == profile && (effects.Length > 0 || attempt >= 2)) return effects;
            last = reported;
        }
        throw new InvalidOperationException($"Profile {profile}: the keyboard kept answering for profile {last}");
    }

    /// <summary>Two equal answers in a row, within range.</summary>
    private static async Task<int> ReadStableAsync(Func<Task<int>> read, int min, int max)
    {
        var previous = await read().ConfigureAwait(false);
        for (var attempt = 0; attempt < 8; attempt++)
        {
            await Task.Delay(20).ConfigureAwait(false);
            var value = await read().ConfigureAwait(false);
            if (value == previous && value >= min && value <= max) return value;
            previous = value;
        }
        throw new InvalidOperationException($"No stable answer from the keyboard (last {previous})");
    }

    internal static bool IsKey(ushort code) => code < FirstChassisCode;
}

/// <summary>Our settings to LLT's Spectrum effects and back. Pure.</summary>
internal static class SpectrumMap
{
    private static readonly Dictionary<LightingEffect, SpectrumKeyboardBacklightEffectType> Types = new()
    {
        [LightingEffect.Static] = SpectrumKeyboardBacklightEffectType.Always,
        [LightingEffect.Breathe] = SpectrumKeyboardBacklightEffectType.ColorPulse,
        [LightingEffect.ColorCycle] = SpectrumKeyboardBacklightEffectType.Smooth,
        [LightingEffect.RainbowWave] = SpectrumKeyboardBacklightEffectType.RainbowWave,
        [LightingEffect.RainbowSpiral] = SpectrumKeyboardBacklightEffectType.RainbowScrew,
        [LightingEffect.ColorWave] = SpectrumKeyboardBacklightEffectType.ColorWave,
        [LightingEffect.ColorChange] = SpectrumKeyboardBacklightEffectType.ColorChange,
        [LightingEffect.Rain] = SpectrumKeyboardBacklightEffectType.Rain,
        [LightingEffect.Ripple] = SpectrumKeyboardBacklightEffectType.Ripple,
        [LightingEffect.Typing] = SpectrumKeyboardBacklightEffectType.Type,
        [LightingEffect.AudioBounce] = SpectrumKeyboardBacklightEffectType.AudioBounce,
        [LightingEffect.AudioRipple] = SpectrumKeyboardBacklightEffectType.AudioRipple,
    };

    /// <param name="s">Normalised settings.</param>
    public static SpectrumKeyboardBacklightEffect ToEffect(LightingSettings s, ushort[] lights)
    {
        var effect = s.Effect ?? LightingEffect.Static;
        var wave = effect is LightingEffect.RainbowWave or LightingEffect.ColorWave;
        return new SpectrumKeyboardBacklightEffect(
            Types[effect],
            !LightingRules.HasSpeed(effect) ? SpectrumKeyboardBacklightSpeed.None : s.Speed switch
            {
                1 => SpectrumKeyboardBacklightSpeed.Speed1,
                3 => SpectrumKeyboardBacklightSpeed.Speed3,
                _ => SpectrumKeyboardBacklightSpeed.Speed2,
            },
            !wave ? SpectrumKeyboardBacklightDirection.None : s.Direction switch
            {
                LightingDirection.RightToLeft => SpectrumKeyboardBacklightDirection.RightToLeft,
                LightingDirection.TopToBottom => SpectrumKeyboardBacklightDirection.TopToBottom,
                LightingDirection.BottomToTop => SpectrumKeyboardBacklightDirection.BottomToTop,
                _ => SpectrumKeyboardBacklightDirection.LeftToRight,
            },
            effect != LightingEffect.RainbowSpiral ? SpectrumKeyboardBacklightClockwiseDirection.None
                : s.Direction == LightingDirection.CounterClockwise ? SpectrumKeyboardBacklightClockwiseDirection.CounterClockwise
                : SpectrumKeyboardBacklightClockwiseDirection.Clockwise,
            s.Color is { } c ? [new RGBColor(c.R, c.G, c.B)] : [],
            // Reacting effects belong to keys only (LLT: IsWholeKeyboardEffect).
            effect is LightingEffect.Ripple or LightingEffect.Typing ? lights.Where(SpectrumBackend.IsKey).ToArray() : lights);
    }

    public static LightingSettings FromEffects(IReadOnlyList<SpectrumKeyboardBacklightEffect> effects)
    {
        var unknown = new LightingSettings(null, null, 2, LightingDirection.LeftToRight);
        if (effects.Count != 1) return unknown;
        var e = effects[0];
        if (!Types.ContainsValue(e.Type)) return unknown;

        var effect = Types.First(kv => kv.Value == e.Type).Key;
        return new LightingSettings(effect,
            e.Colors.Length == 0 ? null : Color.FromArgb(255, e.Colors[0].R, e.Colors[0].G, e.Colors[0].B),
            e.Speed switch
            {
                SpectrumKeyboardBacklightSpeed.Speed1 => 1,
                SpectrumKeyboardBacklightSpeed.Speed3 => 3,
                _ => 2,
            },
            effect == LightingEffect.RainbowSpiral
                ? e.ClockwiseDirection == SpectrumKeyboardBacklightClockwiseDirection.CounterClockwise
                    ? LightingDirection.CounterClockwise
                    : LightingDirection.Clockwise
                : e.Direction switch
                {
                    SpectrumKeyboardBacklightDirection.RightToLeft => LightingDirection.RightToLeft,
                    SpectrumKeyboardBacklightDirection.TopToBottom => LightingDirection.TopToBottom,
                    SpectrumKeyboardBacklightDirection.BottomToTop => LightingDirection.BottomToTop,
                    _ => LightingDirection.LeftToRight,
                });
    }
}

/// <summary>
/// 4-zone keyboards. The hardware can't be read: state is what LLT's library stored last. Works on LLT's selected preset,
/// so Fn+Space (handled by LLT's listener) and the restore after sleep keep working. Not tested on hardware.
/// </summary>
internal sealed class FourZoneBackend(RGBKeyboardBacklightController controller) : ILightingBackend
{
    private RGBKeyboardBacklightPreset _lastPreset = RGBKeyboardBacklightPreset.One;

    public LightingKind Kind => LightingKind.FourZone;

    public async Task<LightingState> GetAsync()
    {
        var (preset, on, _) = await ReadAsync().ConfigureAwait(false);
        return new LightingState(FourZoneMap.FromPreset(preset), Brightness(preset, on), null);
    }

    public async Task<int> GetBrightnessAsync()
    {
        var (preset, on, _) = await ReadAsync().ConfigureAwait(false);
        return Brightness(preset, on);
    }

    public async Task SetBrightnessAsync(int brightness)
    {
        var (preset, _, state) = await ReadAsync().ConfigureAwait(false);
        var level = brightness >= 2 ? RGBKeyboardBacklightBrightness.High : RGBKeyboardBacklightBrightness.Low;
        if (brightness > 0) preset = new(preset.Effect, preset.Speed, level, preset.Zone1, preset.Zone2, preset.Zone3, preset.Zone4);
        await WriteAsync(state, preset, brightness > 0).ConfigureAwait(false);
    }

    public async Task SetEffectAsync(LightingSettings settings)
    {
        var (preset, on, state) = await ReadAsync().ConfigureAwait(false);
        await WriteAsync(state, FourZoneMap.ToPreset(settings, preset), on).ConfigureAwait(false);
    }

    public Task SetProfileAsync(int profile) => throw new NotSupportedException("4-zone keyboards have no firmware profiles");

    private static int Brightness(RGBKeyboardBacklightBacklightPresetDescription preset, bool on) =>
        !on ? 0 : preset.Brightness == RGBKeyboardBacklightBrightness.High ? 2 : 1;

    private async Task<(RGBKeyboardBacklightBacklightPresetDescription Preset, bool On, RGBKeyboardBacklightState State)> ReadAsync()
    {
        var state = await controller.GetStateAsync().ConfigureAwait(false);
        var on = state.SelectedPreset != RGBKeyboardBacklightPreset.Off;
        if (on) _lastPreset = state.SelectedPreset;
        return (state.Presets.GetValueOrDefault(_lastPreset, RGBKeyboardBacklightBacklightPresetDescription.Default), on, state);
    }

    private async Task WriteAsync(RGBKeyboardBacklightState state, RGBKeyboardBacklightBacklightPresetDescription preset, bool on)
    {
        var presets = new Dictionary<RGBKeyboardBacklightPreset, RGBKeyboardBacklightBacklightPresetDescription>(state.Presets) { [_lastPreset] = preset };
        await controller.SetLightControlOwnerAsync(true).ConfigureAwait(false);
        await controller.SetStateAsync(new RGBKeyboardBacklightState(on ? _lastPreset : RGBKeyboardBacklightPreset.Off, presets)).ConfigureAwait(false);
    }
}

/// <summary>Our settings to LLT's 4-zone presets and back. Pure. The firmware has four speeds; we use 1, 2 and 4.</summary>
internal static class FourZoneMap
{
    public static RGBKeyboardBacklightBacklightPresetDescription ToPreset(LightingSettings s, RGBKeyboardBacklightBacklightPresetDescription current)
    {
        var effect = s.Effect switch
        {
            LightingEffect.Breathe => RGBKeyboardBacklightEffect.Breath,
            LightingEffect.ColorCycle => RGBKeyboardBacklightEffect.Smooth,
            LightingEffect.RainbowWave => s.Direction == LightingDirection.RightToLeft ? RGBKeyboardBacklightEffect.WaveRTL : RGBKeyboardBacklightEffect.WaveLTR,
            _ => RGBKeyboardBacklightEffect.Static,
        };
        var speed = s.Speed switch
        {
            1 => RGBKeyboardBacklightSpeed.Slowest,
            3 => RGBKeyboardBacklightSpeed.Fastest,
            _ => RGBKeyboardBacklightSpeed.Slow,
        };
        // Separate zone colours (set in LLT) survive until another colour is picked here.
        if (s.Color is not { } c || c.ToArgb() == ToColor(current.Zone1).ToArgb())
            return new(effect, speed, current.Brightness, current.Zone1, current.Zone2, current.Zone3, current.Zone4);
        var rgb = new RGBColor(c.R, c.G, c.B);
        return new(effect, speed, current.Brightness, rgb, rgb, rgb, rgb);
    }

    public static LightingSettings FromPreset(RGBKeyboardBacklightBacklightPresetDescription p)
    {
        var effect = p.Effect switch
        {
            RGBKeyboardBacklightEffect.Breath => LightingEffect.Breathe,
            RGBKeyboardBacklightEffect.Smooth => LightingEffect.ColorCycle,
            RGBKeyboardBacklightEffect.WaveLTR or RGBKeyboardBacklightEffect.WaveRTL => LightingEffect.RainbowWave,
            _ => LightingEffect.Static,
        };
        return new LightingSettings(effect,
            LightingRules.HasColor(effect, LightingKind.FourZone) ? ToColor(p.Zone1) : null,
            p.Speed switch
            {
                RGBKeyboardBacklightSpeed.Slowest => 1,
                RGBKeyboardBacklightSpeed.Slow => 2,
                _ => 3,
            },
            p.Effect == RGBKeyboardBacklightEffect.WaveRTL ? LightingDirection.RightToLeft : LightingDirection.LeftToRight);
    }

    private static Color ToColor(RGBColor c) => Color.FromArgb(255, c.R, c.G, c.B);
}
