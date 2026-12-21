using System.Drawing;
using LegionMarshal.Core.Lighting;
using LenovoLegionToolkit.Lib;
using Xunit;

namespace LegionMarshal.Core.Tests;

/// <summary>Phase 5: what each effect takes, the mapping to LLT's types, and giving the brightness back. No hardware.</summary>
public sealed class LightingTests
{
    private static readonly Color Blue = Color.FromArgb(0x15, 0x8D, 0xDD);

    private static LightingSettings With(LightingEffect? effect, Color? color = null, int speed = 2,
        LightingDirection direction = LightingDirection.LeftToRight) => new(effect, color, speed, direction);

    public static TheoryData<LightingEffect> AllEffects => new(Enum.GetValues<LightingEffect>());

    [Theory]
    [MemberData(nameof(AllEffects))]
    public void Every_spectrum_effect_survives_the_round_trip(LightingEffect effect)
    {
        foreach (var direction in Enum.GetValues<LightingDirection>())
        foreach (var color in new Color?[] { Blue, null })
        {
            var wanted = LightingRules.Normalize(With(effect, color, 3, direction), LightingKind.SpectrumPerKey, Color.White);
            var read = SpectrumMap.FromEffects([SpectrumMap.ToEffect(wanted, SpectrumBackend.ZoneCodes)]);
            Assert.True(LightingRules.Matches(wanted, read, LightingKind.SpectrumPerKey), $"{wanted} read back as {read}");
        }
    }

    [Fact]
    public void Four_zone_effects_survive_the_round_trip()
    {
        foreach (var effect in LightingRules.Effects(LightingKind.FourZone))
        for (var speed = 1; speed <= 3; speed++)
        foreach (var direction in new[] { LightingDirection.LeftToRight, LightingDirection.RightToLeft })
        {
            var wanted = LightingRules.Normalize(With(effect, Blue, speed, direction), LightingKind.FourZone, Color.White);
            var read = FourZoneMap.FromPreset(FourZoneMap.ToPreset(wanted, RGBKeyboardBacklightBacklightPresetDescription.Default));
            Assert.True(LightingRules.Matches(wanted, read, LightingKind.FourZone), $"{wanted} read back as {read}");
        }
    }

    [Fact]
    public void Four_zone_colours_from_llt_survive_until_another_colour_is_picked()
    {
        var mixed = new RGBKeyboardBacklightBacklightPresetDescription(RGBKeyboardBacklightEffect.Static, RGBKeyboardBacklightSpeed.Slow,
            RGBKeyboardBacklightBrightness.Low, RGBColor.Green, RGBColor.Teal, RGBColor.Purple, RGBColor.Pink);
        var breathe = FourZoneMap.ToPreset(FourZoneMap.FromPreset(mixed) with { Effect = LightingEffect.Breathe }, mixed);
        Assert.Equal((RGBColor.Green, RGBColor.Pink), (breathe.Zone1, breathe.Zone4));

        var blue = FourZoneMap.ToPreset(With(LightingEffect.Static, Blue), mixed);
        Assert.Equal(new RGBColor(0x15, 0x8D, 0xDD), blue.Zone4);
        Assert.Equal(RGBKeyboardBacklightBrightness.Low, blue.Brightness);
    }

    [Fact]
    public void The_zone_list_has_all_24_zones_including_the_one_llt_misses()
    {
        Assert.Equal(24, SpectrumBackend.ZoneCodes.Length);
        Assert.Contains((ushort)0x15, SpectrumBackend.ZoneCodes);
    }

    [Fact]
    public void Reacting_effects_leave_the_chassis_lights_out()
    {
        ushort[] lights = [0x01, 0x18, 0x1F5, 0x5DD];
        Assert.Equal([0x01, 0x18], SpectrumMap.ToEffect(With(LightingEffect.Typing), lights).Keys);
        Assert.Equal(lights, SpectrumMap.ToEffect(With(LightingEffect.Static, Blue), lights).Keys);
    }

    [Fact]
    public void Static_always_gets_a_colour_and_rainbow_never()
    {
        Assert.Equal(Blue, LightingRules.Normalize(With(LightingEffect.Static), LightingKind.SpectrumZones, Blue).Color);
        Assert.Null(LightingRules.Normalize(With(LightingEffect.RainbowWave, Blue), LightingKind.SpectrumZones, Blue).Color);
        Assert.Null(LightingRules.Normalize(With(LightingEffect.Rain), LightingKind.SpectrumZones, Blue).Color); // random
        Assert.Equal(Blue, LightingRules.Normalize(With(LightingEffect.Breathe), LightingKind.FourZone, Blue).Color); // no random there
    }

    [Fact]
    public void Directions_fit_the_effect_and_the_keyboard()
    {
        Assert.Equal(LightingDirection.Clockwise, LightingRules.Normalize(With(LightingEffect.RainbowSpiral), LightingKind.SpectrumZones, Blue).Direction);
        Assert.Equal(LightingDirection.LeftToRight, LightingRules.Normalize(
            With(LightingEffect.RainbowWave, direction: LightingDirection.TopToBottom), LightingKind.SpectrumZones, Blue).Direction);
        Assert.Equal(LightingDirection.TopToBottom, LightingRules.Normalize(
            With(LightingEffect.RainbowWave, direction: LightingDirection.TopToBottom), LightingKind.SpectrumPerKey, Blue).Direction);
    }

    [Fact]
    public void A_different_read_back_is_a_mismatch_but_unused_values_are_ignored()
    {
        const LightingKind k = LightingKind.SpectrumZones;
        Assert.False(LightingRules.Matches(With(LightingEffect.Static, Blue), With(LightingEffect.Static, Color.Red), k));
        Assert.False(LightingRules.Matches(With(LightingEffect.Rain, speed: 1), With(LightingEffect.Rain, speed: 2), k));
        Assert.False(LightingRules.Matches(With(LightingEffect.Rain), With(null), k));
        Assert.True(LightingRules.Matches(With(LightingEffect.Static, Blue, 1), With(LightingEffect.Static, Blue, 3, LightingDirection.RightToLeft), k));
    }

    [Fact]
    public void Several_or_foreign_effects_are_shown_as_other()
    {
        var one = SpectrumMap.ToEffect(With(LightingEffect.Static, Blue), SpectrumBackend.ZoneCodes);
        var aurora = new SpectrumKeyboardBacklightEffect(SpectrumKeyboardBacklightEffectType.AuroraSync, default, default, default, [], []);
        Assert.Null(SpectrumMap.FromEffects([one, one]).Effect);
        Assert.Null(SpectrumMap.FromEffects([]).Effect);
        Assert.Null(SpectrumMap.FromEffects([aurora]).Effect);
    }

    [Theory]
    [InlineData("158DDD", true)]
    [InlineData("FFF", false)]
    [InlineData("-12345", false)]
    [InlineData("GGGGGG", false)]
    [InlineData(null, false)]
    public void Hex_colours(string? hex, bool valid)
    {
        var color = LightingRules.ParseHex(hex);
        Assert.Equal(valid, color is not null);
        if (color is { } c) Assert.Equal(hex, LightingRules.ToHex(c));
    }

    // ------------------------------------------------------------------ off on battery / asleep

    [Theory]
    [InlineData(true, false, false, false, false, true)]  // on battery
    [InlineData(true, false, false, false, true, false)]  // ... but the user turned it on again
    [InlineData(true, true, false, false, false, false)]  // on AC
    [InlineData(false, false, true, true, false, true)]   // asleep
    [InlineData(false, true, true, true, true, true)]     // asleep, whatever the user did before
    [InlineData(false, false, false, true, false, false)] // asleep, option off
    public void When_the_light_goes_off(bool offOnBattery, bool onAc, bool offAsleep, bool asleep, bool userOverride, bool expected) =>
        Assert.Equal(expected, BlankingPolicy.WantOff(offOnBattery, onAc, offAsleep, asleep, userOverride));

    [Fact]
    public void Unplug_sleep_wake_and_plug_in_give_the_brightness_back_once()
    {
        int? saved = null;
        var brightness = 7;
        void Step(bool off)
        {
            var (write, keep) = BlankingPolicy.Decide(off, saved, brightness);
            brightness = write ?? brightness;
            saved = keep;
        }

        Step(off: true);
        Assert.Equal((0, 7), (brightness, saved));
        Step(off: true); // sleep while on battery: 7 is not replaced by 0
        Assert.Equal((0, 7), (brightness, saved));
        Step(off: false);
        Assert.Equal((7, null), (brightness, saved));
    }

    [Fact]
    public void A_light_the_user_turned_off_stays_off() => Assert.Equal((null, null), BlankingPolicy.Decide(wantOff: false, saved: null, current: 0));

    [Fact]
    public void A_light_that_was_off_before_unplugging_is_not_turned_on_later()
    {
        Assert.Equal((null, null), BlankingPolicy.Decide(wantOff: true, saved: null, current: 0));
        Assert.Equal((null, null), BlankingPolicy.Decide(wantOff: false, saved: 7, current: 4)); // already lit again: keep that
    }
}
