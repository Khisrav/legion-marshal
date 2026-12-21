using System.Globalization;

namespace LegionMarshal.Core.Lighting;

public enum LightingKind
{
    None,
    /// <summary>Four colour zones (LLT RGBKeyboardBacklightController).</summary>
    FourZone,
    /// <summary>Spectrum protocol with a row of zones (16IAX10: 24, codes 01..18 hex).</summary>
    SpectrumZones,
    /// <summary>Spectrum protocol, one light per key.</summary>
    SpectrumPerKey,
}

public enum LightingEffect
{
    Static,
    Breathe,
    ColorCycle,
    RainbowWave,
    RainbowSpiral,
    ColorWave,
    ColorChange,
    Rain,
    Ripple,
    Typing,
    AudioBounce,
    AudioRipple,
}

public enum LightingDirection
{
    LeftToRight,
    RightToLeft,
    TopToBottom,
    BottomToTop,
    Clockwise,
    CounterClockwise,
}

/// <param name="Effect">Null: several effects at once, or one this app doesn't offer (made in LLT or Vantage).</param>
/// <param name="Color">Null: random / rainbow colours.</param>
/// <param name="Speed">1 (slow) to 3 (fast).</param>
public sealed record LightingSettings(LightingEffect? Effect, Color? Color, int Speed, LightingDirection Direction);

/// <param name="Profile">Firmware profile 1-6 (Spectrum only).</param>
/// <param name="Empty">The profile holds no effect: the keyboard is dark. On the 16IAX10 profile 6 is this "off" slot.</param>
public sealed record LightingState(LightingSettings Settings, int Brightness, int? Profile, bool Empty = false);

/// <summary>What each effect takes. Follows LLT's Spectrum effect editor. Pure.</summary>
public static class LightingRules
{
    private static readonly LightingDirection[] Horizontal = [LightingDirection.LeftToRight, LightingDirection.RightToLeft];

    public static IReadOnlyList<LightingEffect> Effects(LightingKind kind) => kind switch
    {
        LightingKind.FourZone => [LightingEffect.Static, LightingEffect.Breathe, LightingEffect.ColorCycle, LightingEffect.RainbowWave],
        LightingKind.SpectrumZones or LightingKind.SpectrumPerKey => Enum.GetValues<LightingEffect>(),
        _ => [],
    };

    public static int MaxBrightness(LightingKind kind) => kind == LightingKind.FourZone ? 2 : 9;

    public static bool HasColor(LightingEffect effect, LightingKind kind) => kind == LightingKind.FourZone
        ? effect is LightingEffect.Static or LightingEffect.Breathe
        : effect is not (LightingEffect.RainbowWave or LightingEffect.RainbowSpiral or LightingEffect.AudioBounce or LightingEffect.AudioRipple);

    public static bool CanBeRandom(LightingEffect effect, LightingKind kind) =>
        kind != LightingKind.FourZone && effect != LightingEffect.Static && HasColor(effect, kind);

    public static bool HasSpeed(LightingEffect effect) =>
        effect is not (LightingEffect.Static or LightingEffect.AudioBounce or LightingEffect.AudioRipple);

    public static IReadOnlyList<LightingDirection> Directions(LightingEffect effect, LightingKind kind) => effect switch
    {
        LightingEffect.RainbowSpiral => [LightingDirection.Clockwise, LightingDirection.CounterClockwise],
        LightingEffect.ColorWave or LightingEffect.RainbowWave => kind == LightingKind.SpectrumPerKey
            ? [.. Horizontal, LightingDirection.TopToBottom, LightingDirection.BottomToTop]
            : Horizontal, // one row of zones has no up or down
        _ => [],
    };

    /// <summary>Makes settings valid for their effect; <paramref name="fallback"/> is the colour used when one is required.</summary>
    public static LightingSettings Normalize(LightingSettings s, LightingKind kind, Color fallback)
    {
        var effect = s.Effect ?? LightingEffect.Static;
        var color = !HasColor(effect, kind) ? null : s.Color ?? (CanBeRandom(effect, kind) ? null : (Color?)fallback);
        var directions = Directions(effect, kind);
        return new LightingSettings(effect, color, Math.Clamp(s.Speed, 1, 3),
            directions.Count == 0 || directions.Contains(s.Direction) ? s.Direction : directions[0]);
    }

    /// <summary>Did the keyboard take the write? Compares only what the effect uses.</summary>
    public static bool Matches(LightingSettings wanted, LightingSettings read, LightingKind kind)
    {
        if (wanted.Effect is not { } effect || read.Effect != effect) return false;
        if (HasColor(effect, kind) && wanted.Color?.ToArgb() != read.Color?.ToArgb()) return false;
        if (HasSpeed(effect) && wanted.Speed != read.Speed) return false;
        return Directions(effect, kind).Count == 0 || wanted.Direction == read.Direction;
    }

    public static string Label(LightingEffect effect) => effect switch
    {
        LightingEffect.ColorCycle => "Color cycle",
        LightingEffect.RainbowWave => "Rainbow wave",
        LightingEffect.RainbowSpiral => "Rainbow spiral",
        LightingEffect.ColorWave => "Color wave",
        LightingEffect.ColorChange => "Color change",
        LightingEffect.AudioBounce => "Audio bounce",
        LightingEffect.AudioRipple => "Audio ripple",
        _ => effect.ToString(),
    };

    public static string Label(LightingDirection direction) => direction switch
    {
        LightingDirection.LeftToRight => "Left to right",
        LightingDirection.RightToLeft => "Right to left",
        LightingDirection.TopToBottom => "Top to bottom",
        LightingDirection.BottomToTop => "Bottom to top",
        LightingDirection.CounterClockwise => "Counterclockwise",
        _ => "Clockwise",
    };

    public static string ToHex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Color? ParseHex(string? hex) =>
        hex is { Length: 6 } && int.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgb)
            ? Color.FromArgb(255, (rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255)
            : null;
}

/// <summary>
/// "Off on battery" and "off while asleep": remembers the brightness it took away and gives exactly that back. Pure.
/// </summary>
public static class BlankingPolicy
{
    /// <param name="userOverride">The user turned the light back on while it was blanked: respected until the power source changes.</param>
    public static bool WantOff(bool offOnBattery, bool onAc, bool offAsleep, bool asleep, bool userOverride) =>
        (offAsleep && asleep) || (offOnBattery && !onAc && !userOverride);

    /// <param name="saved">Brightness taken away earlier, or null if the light isn't blanked by us.</param>
    /// <returns>Brightness to write (null = none) and the new saved value once that write succeeded.</returns>
    public static (int? Write, int? Saved) Decide(bool wantOff, int? saved, int current)
    {
        if (wantOff) return current > 0 ? (0, current) : (null, saved);
        return saved is not null && current == 0 ? (saved, null) : (null, null);
    }
}
