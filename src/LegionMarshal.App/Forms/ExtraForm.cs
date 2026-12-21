// Behaviour adapted from G-Helper (https://github.com/seerge/g-helper, app/Extra.cs), GPL-3.0.
using LegionMarshal.App.UI;
using LegionMarshal.Core;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Hardware;
using LegionMarshal.Core.Lighting;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;

namespace LegionMarshal.App.Forms
{
    /// <summary>
    /// Extra settings: the device toggles the machine supports (Fn Lock, Windows key, touchpad, Always-On USB,
    /// Instant Boot, Flip to Start, white keyboard backlight), the automations (ExtraForm.Automations.cs) and app
    /// options. Opens left of the main window.
    /// Every toggle reads its state when the window opens and writes only when the user changes it.
    /// </summary>
    public sealed partial class ExtraForm : RForm
    {
        private readonly MainForm _main;
        private readonly Dictionary<ToggleId, CheckBox> _checks;
        private readonly Dictionary<ToggleId, RComboBox> _combos;
        private readonly Dictionary<ToggleId, DeviceToggleState> _states = new();
        private readonly System.Windows.Forms.Timer _backlightDebounce = new() { Interval = 300 };
        private ToggleId? _sliderToggle;
        private bool _loading;

        public bool PreviewMode { get; set; }

        public ExtraForm(MainForm main)
        {
            _main = main;
            InitializeComponent();

            _checks = new Dictionary<ToggleId, CheckBox>
            {
                [ToggleId.FnLock] = checkFnLock,
                [ToggleId.WinKeyLock] = checkWinKey,
                [ToggleId.TouchpadLock] = checkTouchpad,
                [ToggleId.FlipToStart] = checkFlipToStart,
                [ToggleId.OneLevelWhiteBacklight] = checkBacklight,
            };
            _combos = new Dictionary<ToggleId, RComboBox>
            {
                [ToggleId.AlwaysOnUsb] = comboUsb,
                [ToggleId.InstantBoot] = comboInstantBoot,
            };

            foreach (var (id, check) in _checks)
                check.CheckedChanged += async (_, _) => await CheckChangedAsync(id, check);
            foreach (var (id, combo) in _combos)
                combo.SelectedIndexChanged += async (_, _) => await ComboChangedAsync(id, combo);

            sliderBacklight.ValueChanged += (_, _) =>
            {
                if (_loading) return;
                _backlightDebounce.Stop();
                _backlightDebounce.Start();
            };
            _backlightDebounce.Tick += async (_, _) =>
            {
                _backlightDebounce.Stop();
                await SliderChangedAsync();
            };

            InitAutomationEvents();
            InitKeyboardEvents();
            checkAllowBattery.CheckedChanged += (_, _) =>
            {
                if (_loading || PreviewMode) return;
                CoreHost.PowerModes.SetAllowAllModesOnBattery(checkAllowBattery.Checked);
            };
            checkAutoHide.CheckedChanged += (_, _) =>
            {
                if (_loading || PreviewMode) return;
                Core.Config.AppConfig.Set(ConfigKeys.AutoHide, checkAutoHide.Checked);
                Logger.WriteLine($"Hide window on focus loss: {checkAutoHide.Checked}");
            };
            InitOpenKey();

            toolTip.SetToolTip(checkAutoHide,"G-Helper behaviour: clicking another window hides Legion Marshal. Off: it stays open until you close it or click the tray icon.");


            toolTip.SetToolTip(checkAllowBattery,
                "Lenovo Legion Toolkit blocks these modes on battery by default; the firmware itself allows them.");
            toolTip.SetToolTip(comboUsb, "Keep USB ports powered while the laptop sleeps or is off (charge a phone).");

            ApplyCapabilities(main.Capabilities);
            InitTheme();

            Shown += (_, _) => PositionNextToMain();
            VisibleChanged += async (_, _) =>
            {
                if (!Visible) return;
                PositionNextToMain();
                await LoadAsync();
            };
            Deactivate += async (_, _) => await _main.AutoHideIfInactiveAsync();
        }

        /// <summary>Unsupported toggles are hidden, and a section header disappears with its last row.</summary>
        private void ApplyCapabilities(CapabilitySnapshot snap)
        {
            SuspendLayout();

            var rgb = snap.HasAny(Capability.RgbKeyboard, Capability.SpectrumKeyboard);
            var multiLevel = snap.Has(Capability.WhiteKeyboardBacklight) && !rgb;
            _sliderToggle = multiLevel ? ToggleId.WhiteBacklight : null;

            // Work from the capability flags, not Control.Visible: that reads false while the window is hidden.
            var fnLock = snap.Has(Capability.FnLock);
            var winKey = snap.Has(Capability.WinKeyLock);
            var touchpad = snap.Has(Capability.TouchpadLock);
            var oneLevel = snap.Has(Capability.OneLevelWhiteKeyboardBacklight) && !rgb && !multiLevel;
            checkFnLock.Visible = fnLock;
            checkWinKey.Visible = winKey;
            checkTouchpad.Visible = touchpad;
            checkBacklight.Visible = oneLevel;
            sliderBacklight.Visible = multiLevel || rgb;
            panelKbSpeed.Visible = panelKbChecks.Visible = rgb;
            panelKbDirection.Visible = rgb;
            panelKbProfile.Visible = snap.Has(Capability.SpectrumKeyboard);
            var keyboardRows = fnLock || winKey || touchpad || oneLevel;
            panelKeyboard.Visible = keyboardRows;
            panelKeyboardHeader.Visible = keyboardRows || multiLevel || rgb;

            var usb = snap.Has(Capability.AlwaysOnUsb);
            var instantBoot = snap.Has(Capability.InstantBoot);
            var flip = snap.Has(Capability.FlipToStart);
            panelUsb.Visible = usb;
            panelInstantBoot.Visible = instantBoot;
            checkFlipToStart.Visible = panelPower.Visible = flip;
            panelPowerHeader.Visible = usb || instantBoot || flip;

            var modes = snap.Has(Capability.PowerMode);
            checkAllowBattery.Visible = modes;
            panelAutoMode.Visible = panelAutoGame.Visible = modes;
            checkFnQ.Visible = panelAutoChecks.Visible = snap.Has(Capability.CustomMode);
            panelAutoGpu.Visible = snap.Has(Capability.GpuMode);
            panelAutoScreen.Visible = snap.Has(Capability.RefreshRate);
            panelAutoHeader.Visible = modes || snap.HasAny(Capability.GpuMode, Capability.RefreshRate);
            panelSettings.Visible = panelSettingsHeader.Visible = true; // the window option is always there

            ResumeLayout(true);
        }

        /// <summary>G-Helper Keyboard_Shown: left of the main window, bottoms aligned when taller.</summary>
        private void PositionNextToMain()
        {
            if (Height > _main.Height)
            {
                var top = _main.Top + _main.Height - Height;
                Top = top < 0 ? _main.Top : top;
            }
            else
            {
                Top = _main.Top;
            }
            Left = _main.Left - Width - 5;
        }

        // ----------------------------------------------------------------------------- load

        private async Task LoadAsync()
        {
            if (PreviewMode || !CoreHost.IsInitialized) return;

            _loading = true;
            try
            {
                checkAllowBattery.Checked = CoreHost.PowerModes.AllowAllModesOnBattery;
                checkAutoHide.Checked = Core.Config.AppConfig.Is(ConfigKeys.AutoHide);
                ShowAutomations((await CoreHost.Screen.GetAsync(withOverdrive: false)).AvailableHz, _main.AvailableModes, _main.AvailableGpuModes, CoreHost.Screen.Auto);
                ShowOpenKey();
                if (_main.Capabilities.HasAny(Capability.SpectrumKeyboard, Capability.RgbKeyboard))
                {
                    await CoreHost.Lighting.DetectAsync();
                    await CoreHost.Lighting.GetAsync();
                    ShowLighting();
                }

                foreach (var (id, check) in _checks.Where(kv => kv.Value.Visible))
                {
                    var state = await CoreHost.Toggles.GetAsync(id);
                    ShowCheck(id, check, state);
                }

                foreach (var (id, combo) in _combos.Where(kv => kv.Value.Parent?.Visible == true))
                {
                    var state = await CoreHost.Toggles.GetAsync(id);
                    ShowCombo(id, combo, state);
                }

                if (_sliderToggle is { } sliderId)
                {
                    var state = await CoreHost.Toggles.GetAsync(sliderId);
                    ShowSlider(sliderId, state);
                }
            }
            catch (Exception ex)
            {
                Logger.Error("Extra: load", ex);
            }
            finally
            {
                _loading = false;
            }
        }

        private void ShowCheck(ToggleId id, CheckBox check, DeviceToggleState? state)
        {
            // An unreadable state (normally: not elevated) is shown as unknown, and the box can't be changed.
            check.Enabled = state is not null;
            if (state is null)
            {
                check.CheckState = CheckState.Indeterminate;
                return;
            }
            _states[id] = state;
            check.Checked = state.IsOn;
        }

        private void ShowCombo(ToggleId id, RComboBox combo, DeviceToggleState? state)
        {
            combo.Enabled = state is not null;
            if (state is null) return;
            _states[id] = state;
            combo.Items.Clear();
            combo.Items.AddRange(state.Labels.Cast<object>().ToArray());
            combo.SelectedIndex = state.Index;
        }

        private void ShowSlider(ToggleId id, DeviceToggleState? state)
        {
            sliderBacklight.Enabled = state is not null;
            if (state is null) return;
            _states[id] = state;
            sliderBacklight.Max = Math.Max(1, state.Values.Count - 1);
            sliderBacklight.Value = Math.Max(0, state.Index);
            toolTip.SetToolTip(sliderBacklight, "Keyboard backlight: " + string.Join(" / ", state.Labels));
        }

        // ----------------------------------------------------------------------------- user changes

        private async Task CheckChangedAsync(ToggleId id, CheckBox check)
        {
            if (_loading || PreviewMode) return;
            var on = check.Checked;
            if (!await WriteAsync(id, on ? "On" : "Off"))
            {
                _loading = true;
                check.Checked = !on;
                _loading = false;
                return;
            }
            if (id == ToggleId.FnLock) _main.VisualiseFnLock(on);
        }

        private async Task ComboChangedAsync(ToggleId id, RComboBox combo)
        {
            if (_loading || PreviewMode || !_states.TryGetValue(id, out var state) || combo.SelectedIndex < 0) return;
            var index = combo.SelectedIndex;
            if (index == state.Index) return;

            if (await WriteAsync(id, state.Values[index]))
            {
                _states[id] = state with { Index = index };
            }
            else
            {
                _loading = true;
                combo.SelectedIndex = state.Index;
                _loading = false;
            }
        }

        private async Task SliderChangedAsync()
        {
            if (PreviewMode || _sliderToggle is not { } id || !_states.TryGetValue(id, out var state)) return;
            var index = Math.Clamp(sliderBacklight.Value, 0, state.Values.Count - 1);
            if (index == state.Index) return;

            if (await WriteAsync(id, state.Values[index]))
            {
                _states[id] = state with { Index = index };
            }
            else
            {
                _loading = true;
                sliderBacklight.Value = Math.Max(0, state.Index);
                _loading = false;
            }
        }

        private async Task<bool> WriteAsync(ToggleId id, string value)
        {
            Enabled = false;
            try
            {
                if (await CoreHost.Toggles.SetAsync(id, value)) return true;
                _main.WithoutAutoHide(() => MessageBox.Show(this,
                    $"Couldn't change {ModeMapping.DisplayName(id)}. Details are in the log.",
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
                return false;
            }
            finally
            {
                Enabled = true;
            }
        }

        // ----------------------------------------------------------------------------- preview (--render-ui)

        public void ApplyPreviewState()
        {
            PreviewMode = true;
            _loading = true;
            checkFnLock.Checked = true;
            checkWinKey.Checked = false;
            checkTouchpad.Checked = false;
            checkBacklight.Checked = true;
            comboUsb.Items.AddRange(["Off", "On when sleeping", "On always"]);
            comboUsb.SelectedIndex = 1;
            comboInstantBoot.Items.AddRange(["Off", "AC adapter", "USB-C PD", "AC adapter + USB-C PD"]);
            comboInstantBoot.SelectedIndex = 0;
            checkFlipToStart.Checked = true;
            checkAllowBattery.Checked = false;
            ShowLighting(LightingKind.SpectrumZones, MainForm.PreviewLighting);
            ShowAutomations([60, 75, 100, 120, 165], Enum.GetValues<PerformanceMode>(), Enum.GetValues<GpuMode>(), screenAuto: true);
            _loading = false;
        }
    }
}
