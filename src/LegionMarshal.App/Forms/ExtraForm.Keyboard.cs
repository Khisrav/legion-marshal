using LegionMarshal.App.UI;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Lighting;

namespace LegionMarshal.App.Forms
{
    /// <summary>Keyboard lighting details in the Extra window: brightness, speed, direction, random colours, profile, off options.</summary>
    public sealed partial class ExtraForm
    {
        private readonly System.Windows.Forms.Timer _brightnessDebounce = new() { Interval = 250 };
        private bool _showingLighting;

        private static LightingService Lights => CoreHost.Lighting;

        private bool Editable => !_loading && !_showingLighting && !PreviewMode && CoreHost.IsInitialized;

        private void InitKeyboardEvents()
        {
            // The same slider serves white keyboards (_sliderToggle, ExtraForm.cs).
            sliderBacklight.ValueChanged += (_, _) =>
            {
                if (!Editable || _sliderToggle is not null) return;
                _brightnessDebounce.Stop();
                _brightnessDebounce.Start();
            };
            _brightnessDebounce.Tick += async (_, _) =>
            {
                _brightnessDebounce.Stop();
                var value = sliderBacklight.Value;
                if (Lights.Last?.Brightness != value) await _main.ChangeLightingAsync(() => Lights.SetBrightnessAsync(value));
            };
            Disposed += (_, _) => _brightnessDebounce.Dispose();

            comboKbSpeed.SelectionChangeCommitted += async (_, _) =>
            {
                var speed = comboKbSpeed.SelectedIndex + 1;
                if (Editable && speed > 0) await _main.ChangeLightingAsync(() => Lights.SetSpeedAsync(speed));
            };
            comboKbDirection.SelectionChangeCommitted += async (_, _) =>
            {
                if (Editable && comboKbDirection.SelectedItem is Choice<LightingDirection> d)
                    await _main.ChangeLightingAsync(() => Lights.SetDirectionAsync(d.Value));
            };
            comboKbProfile.SelectionChangeCommitted += async (_, _) =>
            {
                var profile = comboKbProfile.SelectedIndex + 1;
                if (Editable && profile > 0) await _main.ChangeLightingAsync(() => Lights.SetProfileAsync(profile));
            };
            checkKbRandom.CheckedChanged += async (_, _) =>
            {
                var random = checkKbRandom.Checked;
                if (Editable) await _main.ChangeLightingAsync(() => Lights.SetRandomAsync(random));
            };
            checkKbBattery.CheckedChanged += async (_, _) =>
            {
                if (Editable) await Lights.SetOffOnBatteryAsync(checkKbBattery.Checked);
            };
            checkKbSleep.CheckedChanged += (_, _) =>
            {
                if (Editable) Lights.SetOffAsleep(checkKbSleep.Checked);
            };

            toolTip.SetToolTip(comboKbProfile, "The keyboard stores six profiles. Effects you pick replace the one in the current profile.");
            toolTip.SetToolTip(checkKbBattery, "The brightness comes back when you plug in. Turning the light on yourself wins until then.");
            toolTip.SetToolTip(checkKbSleep, "Turns the light off when the laptop goes to sleep and gives the brightness back when it wakes.");
        }

        internal void ShowLighting()
        {
            if (PreviewMode || !CoreHost.IsInitialized || Lights.Kind == LightingKind.None) return;
            ShowLighting(Lights.Kind, Lights.Last);
        }

        private void ShowLighting(LightingKind kind, LightingState? state)
        {
            _showingLighting = true;
            try
            {
                sliderBacklight.Enabled = state is not null;
                if (!_brightnessDebounce.Enabled)
                {
                    sliderBacklight.Max = LightingRules.MaxBrightness(kind);
                    sliderBacklight.Value = state?.Brightness ?? 0;
                }
                toolTip.SetToolTip(sliderBacklight, $"Keyboard brightness: {state?.Brightness.ToString() ?? "?"} of {LightingRules.MaxBrightness(kind)}");

                var effect = state?.Settings.Effect;
                Fill(comboKbSpeed, state?.Settings.Speed ?? 2, [new("Slow", 1), new("Medium", 2), new("Fast", 3)]);
                comboKbSpeed.Enabled = effect is { } e1 && LightingRules.HasSpeed(e1);

                var directions = effect is { } e2 ? LightingRules.Directions(e2, kind) : [];
                Fill(comboKbDirection, state?.Settings.Direction ?? LightingDirection.LeftToRight, directions.Count == 0
                    ? [new Choice<LightingDirection>("-", LightingDirection.LeftToRight)]
                    : directions.Select(d => new Choice<LightingDirection>(LightingRules.Label(d), d)).ToList());
                comboKbDirection.Enabled = directions.Count > 0;

                Fill(comboKbProfile, state?.Profile ?? 1, Enumerable.Range(1, 6)
                    .Select(p => new Choice<int>(state is { Empty: true } && state.Profile == p ? $"{p} (off)" : $"{p}", p)).ToList());

                checkKbRandom.Enabled = effect is { } e3 && LightingRules.CanBeRandom(e3, kind);
                checkKbRandom.Checked = checkKbRandom.Enabled && state?.Settings.Color is null;
                if (!PreviewMode)
                {
                    checkKbBattery.Checked = Lights.OffOnBattery;
                    checkKbSleep.Checked = Lights.OffAsleep;
                }
            }
            finally
            {
                _showingLighting = false;
            }
        }
    }
}
