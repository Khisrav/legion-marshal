// Behaviour adapted from G-Helper (https://github.com/seerge/g-helper, app/Settings.cs and app/Program.cs), GPL-3.0.
using System.Runtime.InteropServices;
using LegionMarshal.App.UI;
using LegionMarshal.Core;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Hardware;
using LegionMarshal.Core.Lighting;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;

namespace LegionMarshal.App.Forms
{
    public partial class MainForm : RForm
    {
        private readonly Dictionary<Control, bool> _shown = new();
        private readonly Dictionary<PerformanceMode, RButton> _modeButtons;
        private readonly Dictionary<GpuMode, RButton> _gpuButtons;
        private readonly System.Windows.Forms.Timer _sensorTimer = new() { Interval = 2000 };
        private readonly System.Windows.Forms.Timer _batteryDebounce = new() { Interval = 400 };

        private CapabilitySnapshot _caps = CapabilitySnapshot.Empty;
        private ScreenState? _screen;
        private BatteryChargeMode? _batteryMode;
        private bool? _fnLock;
        private bool _servicesHooked;
        private bool _updatingSlider;
        private bool _busyMode, _busyGpu, _busyScreen, _busyBattery, _refreshing;
        private string _gpuTip = "";
        private string _sensorTip = "";
        private ExtraForm? _extra;
        private FansForm? _fansForm;
        private long _lastAutoHide;
        private long _lastDeactivate;
        private readonly ToolTip _toolTip = new();
        private bool _suppressAutoHide;

        public event EventHandler? AboutRequested;
        public event EventHandler? DiagnosticsRequested;
        public event EventHandler? QuitRequested;
        public event EventHandler<bool>? StartupToggled;

        /// <summary>Mode, GPU mode or available modes changed: the tray menu rebuilds itself.</summary>
        public event EventHandler? StateChanged;

        /// <summary>Text for the tray icon tooltip (mode + last sensor line), like G-Helper's tray tip.</summary>
        public event EventHandler<string>? TrayTextChanged;

        /// <summary>--render-ui: show a fixed sample state, never touch the hardware.</summary>
        public bool PreviewMode { get; set; }

        /// <summary>Set by TrayContext; the Extra window changes it. Null in --render-ui.</summary>
        internal GlobalHotkey? Hotkey { get; set; }

        public CapabilitySnapshot Capabilities => _caps;
        public PerformanceMode? CurrentMode { get; private set; }
        public GpuMode? CurrentGpu { get; private set; }
        public IReadOnlyList<PerformanceMode> AvailableModes { get; private set; } = [];
        public IReadOnlyList<GpuMode> AvailableGpuModes { get; private set; } = [];

        public MainForm()
        {
            InitializeComponent();
            InitTheme(true);

            buttonSilent.BorderColor = colorEco;
            buttonBalanced.BorderColor = colorStandard;
            buttonTurbo.BorderColor = colorTurbo;
            buttonExtreme.BorderColor = colorTurbo;
            buttonFans.BorderColor = colorCustom;
            buttonEco.BorderColor = colorEco;
            buttonStandard.BorderColor = colorStandard;
            buttonOptimized.BorderColor = colorEco;
            buttonUltimate.BorderColor = colorTurbo;
            buttonScreenAuto.BorderColor = colorStandard;
            button60Hz.BorderColor = colorGray;
            button120Hz.BorderColor = colorStandard;
            buttonOverdrive.BorderColor = colorTurbo;
            buttonKeyboardColor.BorderColor = colorGray;

            _modeButtons = new Dictionary<PerformanceMode, RButton>
            {
                [PerformanceMode.Silent] = buttonSilent,
                [PerformanceMode.Balanced] = buttonBalanced,
                [PerformanceMode.Turbo] = buttonTurbo,
                [PerformanceMode.Extreme] = buttonExtreme,
                [PerformanceMode.Custom] = buttonFans,
            };
            _gpuButtons = new Dictionary<GpuMode, RButton>
            {
                [GpuMode.Eco] = buttonEco,
                [GpuMode.Standard] = buttonStandard,
                [GpuMode.Optimized] = buttonOptimized,
                [GpuMode.Ultimate] = buttonUltimate,
            };

            labelVersion.Text = $"{AppInfo.Name} {AppInfo.VersionString}";
            labelVersion.Click += (_, _) => AboutRequested?.Invoke(this, EventArgs.Empty);
            buttonAbout.Click += (_, _) => AboutRequested?.Invoke(this, EventArgs.Empty);
            buttonDiagnostics.Click += (_, _) => DiagnosticsRequested?.Invoke(this, EventArgs.Empty);
            buttonQuit.Click += (_, _) => QuitRequested?.Invoke(this, EventArgs.Empty);

            // G-Helper: "Fans + Power" opens the Fans window (Custom is picked there, in the tray menu or with Fn+Q)
            // and shows the Custom border while Custom is active.
            foreach (var (mode, button) in _modeButtons.Where(kv => kv.Key != PerformanceMode.Custom))
                button.Click += async (_, _) => await SetModeAsync(mode);
            buttonFans.Click += (_, _) => ToggleFans();
            foreach (var (mode, button) in _gpuButtons)
            {
                button.Click += async (_, _) => await SetGpuAsync(mode);
                button.MouseEnter += (_, _) => labelTipGPU.Text = GpuTip(mode);
                button.MouseLeave += (_, _) => labelTipGPU.Text = _gpuTip;
            }

            buttonScreenAuto.Click += async (_, _) => await ScreenClickAsync(() => CoreHost.Screen.SetAutoAsync());
            button60Hz.Click += async (_, _) => await ScreenClickAsync(() => CoreHost.Screen.SetRefreshAsync(_screen?.LowHz ?? 60));
            button120Hz.Click += async (_, _) => await ScreenClickAsync(() => CoreHost.Screen.SetRefreshAsync(_screen?.MaxHz ?? 60));
            buttonOverdrive.Click += async (_, _) => await ScreenClickAsync(() => CoreHost.Screen.SetOverdriveAsync(_screen?.Overdrive != true));
            buttonScreenAuto.MouseEnter += (_, _) => labelTipScreen.Text = "One rate plugged in, one on battery (Extra)";
            button60Hz.MouseEnter += (_, _) => labelTipScreen.Text = "60Hz: saves battery";
            button120Hz.MouseEnter += (_, _) => labelTipScreen.Text = "Highest refresh rate of the panel";
            buttonOverdrive.MouseEnter += (_, _) => labelTipScreen.Text = "Overdrive: faster pixel response, may add ghosting";
            foreach (var b in new[] { buttonScreenAuto, button60Hz, button120Hz, buttonOverdrive })
                b.MouseLeave += (_, _) => labelTipScreen.Text = "";

            sliderBattery.ValueChanged += SliderBattery_ValueChanged;
            _batteryDebounce.Tick += async (_, _) =>
            {
                _batteryDebounce.Stop();
                await SetBatteryAsync(ModeMapping.FromSlider(sliderBattery.Value));
            };

            InitKeyboardEvents();
            buttonFnLock.Click += async (_, _) => await ToggleFnLockAsync();
            buttonKeyboard.Click += (_, _) => ToggleExtra();
            buttonTopmost.Click += (_, _) => SetTopmost(!AppConfig.Is(ConfigKeys.Topmost));
            _toolTip.SetToolTip(buttonTopmost, "Keep this window above other windows");
            ApplyTopmost();

            _sensorTimer.Tick += async (_, _) => await PollSensorsAsync();

            Deactivate += MainForm_Deactivate;
            FormClosing += MainForm_FormClosing;
            Resize += (_, _) => DockToTray();
            VisibleChanged += MainForm_VisibleChanged;
        }

        // ----------------------------------------------------------------------------- capabilities

        /// <summary>Shows only what this machine supports. Unsupported sections are hidden, never greyed out.</summary>
        public void ApplyCapabilities(CapabilitySnapshot snap)
        {
            _caps = snap;
            SuspendLayout();

            Text = $"{AppInfo.Name} - {snap.Device.DisplayName}";

            Show(snap.Has(Capability.PowerMode), panelPerformance);
            Show(snap.Has(Capability.ExtremeMode), buttonExtreme);
            Show(snap.Has(Capability.CustomMode), buttonFans);
            FitColumns(tablePerf);

            Show(snap.Has(Capability.GpuMode), panelGPU);
            FitColumns(tableGPU);

            Show(snap.Has(Capability.RefreshRate), buttonScreenAuto, button60Hz, button120Hz);
            Show(snap.Has(Capability.OverDrive), buttonOverdrive);
            Show(snap.HasAny(Capability.RefreshRate, Capability.OverDrive), panelScreen);
            FitColumns(tableScreen);

            Show(snap.HasAny(Capability.SpectrumKeyboard, Capability.RgbKeyboard), comboKeyboard, buttonKeyboardColor);
            Show(snap.Has(Capability.FnLock), buttonFnLock);
            labelBacklight.Text = snap.HasAny(Capability.WhiteKeyboardBacklight, Capability.OneLevelWhiteKeyboardBacklight) ? "White backlight: brightness in Extra"
                : "";
            FitColumns(tableLayoutKeyboard);

            Show(snap.Has(Capability.BatteryMode), panelBattery);

            ResumeLayout(true);
            DockToTray();
        }

        /// <summary>
        /// Second start-up step: asks the services which modes exist (hides the rest) and reads the current state.
        /// Read-only: nothing is written to the hardware here.
        /// </summary>
        public async Task InitializeStateAsync()
        {
            HookServices();

            if (_caps.Has(Capability.PowerMode))
            {
                AvailableModes = await CoreHost.PowerModes.GetAvailableAsync();
                if (AvailableModes.Count > 0)
                {
                    foreach (var (mode, button) in _modeButtons)
                        Show(AvailableModes.Contains(mode), button);
                    FitColumns(tablePerf);
                }
            }

            if (_caps.Has(Capability.GpuMode))
            {
                AvailableGpuModes = await CoreHost.GpuModes.GetAvailableAsync();
                foreach (var (mode, button) in _gpuButtons)
                    Show(AvailableGpuModes.Contains(mode), button);
                Show(AvailableGpuModes.Count >= 2, panelGPU);
                FitColumns(tableGPU);
            }

            await RefreshStateAsync();
            DockToTray();
        }

        private void HookServices()
        {
            if (_servicesHooked || !CoreHost.IsInitialized) return;
            _servicesHooked = true;

            CoreHost.PowerModes.ModeChanged += (_, mode) => OnUi(() =>
            {
                VisualiseMode(mode);
                _fansForm?.OnModeChanged(mode);
                StateChanged?.Invoke(this, EventArgs.Empty);
            });
            CoreHost.Screen.Changed += (_, _) => OnUi(async () => await RefreshScreenAsync());
            CoreHost.GpuModes.ModeWritten += (_, mode) => OnUi(() =>
            {
                if (_busyGpu) return; // a click updates the window itself
                VisualiseGpu(mode);
                StateChanged?.Invoke(this, EventArgs.Empty);
            });
            CoreHost.Lighting.Changed += (_, _) => OnUi(ShowLighting);
            CoreHost.PowerSource.Changed += (_, _) => OnUi(async () =>
            {
                if (Visible) await PollSensorsAsync();
            });
        }

        // ----------------------------------------------------------------------------- state refresh

        /// <summary>Re-reads everything the window shows. Runs on show, because Fn keys change things behind our back.</summary>
        public async Task RefreshStateAsync()
        {
            if (PreviewMode || !CoreHost.IsInitialized || _refreshing) return;
            _refreshing = true;
            try
            {
                if (_shown.GetValueOrDefault(panelPerformance, true) && _caps.Has(Capability.PowerMode))
                {
                    var mode = await CoreHost.PowerModes.GetAsync();
                    if (mode is not null) VisualiseMode(mode.Value);
                }

                if (_shown.GetValueOrDefault(panelGPU, true) && _caps.Has(Capability.GpuMode) && !_busyGpu)
                {
                    var gpu = await CoreHost.GpuModes.GetAsync();
                    if (gpu is not null) VisualiseGpu(gpu.Value);
                }

                if (_caps.HasAny(Capability.RefreshRate, Capability.OverDrive)) await RefreshScreenAsync();

                if (_caps.HasAny(Capability.SpectrumKeyboard, Capability.RgbKeyboard))
                {
                    await CoreHost.Lighting.DetectAsync();
                    await CoreHost.Lighting.GetAsync();
                    ShowLighting();
                }

                if (_caps.Has(Capability.BatteryMode) && !_busyBattery && !_batteryDebounce.Enabled)
                {
                    var battery = await CoreHost.Battery.GetModeAsync();
                    if (battery is not null) VisualiseBattery(battery.Value);
                }

                if (_caps.Has(Capability.FnLock))
                {
                    var fn = await CoreHost.Toggles.GetAsync(ToggleId.FnLock);
                    if (fn is not null) VisualiseFnLock(fn.IsOn);
                }

                StateChanged?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception ex)
            {
                Logger.Error("Refresh state", ex);
            }
            finally
            {
                _refreshing = false;
            }
        }

        private async Task RefreshScreenAsync()
        {
            if (PreviewMode || _busyScreen) return;
            var state = await CoreHost.Screen.GetAsync(withOverdrive: _caps.Has(Capability.OverDrive));
            VisualiseScreen(state);
        }

        // ----------------------------------------------------------------------------- performance mode

        /// <summary>Tray menu entry point.</summary>
        public Task RequestModeAsync(PerformanceMode mode) => SetModeAsync(mode);

        private async Task SetModeAsync(PerformanceMode mode)
        {
            if (_busyMode || PreviewMode) return;
            _busyMode = true;
            var previous = CurrentMode;
            VisualiseMode(mode);
            try
            {
                var result = await CoreHost.PowerModes.SetAsync(mode);

                if (result == ModeChangeResult.NeedsAc)
                {
                    var answer = WithoutAutoHide(() => MessageBox.Show(this,
                        $"Lenovo limits {ModeMapping.DisplayName(mode)} to AC power by default (Lenovo Legion Toolkit does the same).\n\n" +
                        "Allow Turbo, Extreme and Custom on battery from now on? You can change this in Extra → Other.",
                        AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Question));
                    if (answer == DialogResult.Yes)
                    {
                        CoreHost.PowerModes.SetAllowAllModesOnBattery(true);
                        result = await CoreHost.PowerModes.SetAsync(mode);
                    }
                }

                if (result != ModeChangeResult.Ok)
                {
                    if (previous is not null) VisualiseMode(previous.Value);
                    else ClearMode();
                    if (result is ModeChangeResult.Failed or ModeChangeResult.Unsupported)
                        WithoutAutoHide(() => MessageBox.Show(this,
                            $"Couldn't switch to {ModeMapping.DisplayName(mode)}. Details are in the log (Open log in the tray menu).",
                            AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
                }
            }
            finally
            {
                _busyMode = false;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void VisualiseMode(PerformanceMode mode)
        {
            CurrentMode = mode;
            foreach (var (m, button) in _modeButtons) button.Activated = m == mode;
            labelPerf.Text = $"Mode: {ModeMapping.DisplayName(mode)}";
            panelPerformance.AccessibleName = labelPerf.Text;
            RaiseTrayText();
        }

        private void ClearMode()
        {
            CurrentMode = null;
            foreach (var button in _modeButtons.Values) button.Activated = false;
            labelPerf.Text = "Performance Mode";
        }

        // ----------------------------------------------------------------------------- GPU mode

        public Task RequestGpuAsync(GpuMode mode) => SetGpuAsync(mode);

        private async Task SetGpuAsync(GpuMode mode)
        {
            if (_busyGpu || PreviewMode || mode == CurrentGpu) return;

            var from = CurrentGpu;
            var restartChoice = DialogResult.No;
            if (from is { } f && ModeMapping.RequiresRestart(f, mode))
            {
                restartChoice = WithoutAutoHide(() => MessageBox.Show(this,
                    $"Switching {(mode == GpuMode.Ultimate ? "to" : "from")} Ultimate changes how the screen is connected (MUX) " +
                    "and takes effect after a restart.\n\n" +
                    $"Yes: switch to {ModeMapping.DisplayName(mode)} and restart now\n" +
                    "No: switch now, restart later\n" +
                    "Cancel: keep the current mode",
                    AppInfo.Name, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question));
                if (restartChoice == DialogResult.Cancel) return;
            }

            _busyGpu = true;
            foreach (var b in _gpuButtons.Values) b.Enabled = false;
            labelTipGPU.Text = _gpuTip = $"Switching to {ModeMapping.DisplayName(mode)}...";
            try
            {
                var outcome = await CoreHost.GpuModes.SetAsync(mode, from);
                switch (outcome.Result)
                {
                    case GpuChangeResult.Ok:
                        _gpuTip = "";
                        VisualiseGpu(mode);
                        break;

                    case GpuChangeResult.RestartRequired:
                        _gpuTip = $"{ModeMapping.DisplayName(mode)} takes effect after a restart";
                        VisualiseGpu(mode);
                        if (restartChoice == DialogResult.Yes) await CoreHost.GpuModes.RestartAsync();
                        break;

                    case GpuChangeResult.DgpuInUse:
                        _gpuTip = outcome.Message ?? "";
                        var now = await CoreHost.GpuModes.GetAsync();
                        if (now is not null) VisualiseGpu(now.Value);
                        WithoutAutoHide(() => MessageBox.Show(this, outcome.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information));
                        break;

                    default:
                        _gpuTip = "";
                        if (from is not null) VisualiseGpu(from.Value);
                        WithoutAutoHide(() => MessageBox.Show(this,
                            $"Couldn't switch to {ModeMapping.DisplayName(mode)}: {outcome.Message}\n\nDetails are in the log.",
                            AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
                        break;
                }
            }
            finally
            {
                foreach (var b in _gpuButtons.Values) b.Enabled = true;
                labelTipGPU.Text = _gpuTip;
                _busyGpu = false;
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void VisualiseGpu(GpuMode mode)
        {
            CurrentGpu = mode;
            foreach (var (m, button) in _gpuButtons) button.Activated = m == mode;
            labelGPU.Text = $"GPU Mode: {GpuLabel(mode)}";
            panelGPU.AccessibleName = labelGPU.Text;
            RaiseTrayText();
        }

        private static string GpuLabel(GpuMode mode) => mode switch
        {
            GpuMode.Eco => "iGPU only",
            GpuMode.Standard => "iGPU + dGPU",
            GpuMode.Optimized => "Auto (dGPU off on battery)",
            GpuMode.Ultimate => "dGPU exclusive",
            _ => mode.ToString(),
        };

        private static string GpuTip(GpuMode mode) => mode switch
        {
            GpuMode.Eco => "Disables the dGPU to save battery",
            GpuMode.Standard => "Hybrid: the dGPU stays available",
            GpuMode.Optimized => "Hybrid; the dGPU disconnects on battery when idle",
            GpuMode.Ultimate => "Screen runs on the dGPU (MUX). Needs a restart",
            _ => "",
        };

        // ----------------------------------------------------------------------------- screen

        private async Task ScreenClickAsync(Func<Task> action)
        {
            if (_busyScreen || PreviewMode) return;
            _busyScreen = true;
            try
            {
                await action();
            }
            finally
            {
                _busyScreen = false;
            }
            await RefreshScreenAsync();
        }

        private Task ScreenClickAsync(Func<Task<bool>> action) => ScreenClickAsync(async () =>
        {
            if (!await action())
                WithoutAutoHide(() => MessageBox.Show(this, "Couldn't change the screen setting. Details are in the log.",
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
        });

        private void VisualiseScreen(ScreenState s)
        {
            _screen = s;

            if (_caps.Has(Capability.RefreshRate))
            {
                // A single-rate panel has nothing to switch: hide the rate buttons.
                var wasShown = _shown.GetValueOrDefault(buttonScreenAuto, true);
                if (wasShown != s.CanSwitchRate)
                {
                    Show(s.CanSwitchRate, buttonScreenAuto, button60Hz, button120Hz);
                    Show(s.CanSwitchRate || _caps.Has(Capability.OverDrive), panelScreen);
                    FitColumns(tableScreen);
                }
            }

            button60Hz.Text = $"{s.LowHz}Hz";
            button120Hz.Text = $"{s.MaxHz}Hz";
            buttonScreenAuto.Activated = s.Auto;
            button60Hz.Activated = !s.Auto && s.CurrentHz == s.LowHz;
            button120Hz.Activated = !s.Auto && s.CurrentHz == s.MaxHz && s.MaxHz != s.LowHz;
            buttonOverdrive.Activated = s.Overdrive == true;

            labelScreen.Text = s.CurrentHz > 0
                ? $"Laptop Screen: {s.CurrentHz}Hz{(s.Overdrive == true ? " + Overdrive" : "")}"
                : "Laptop Screen";
        }

        // ----------------------------------------------------------------------------- battery

        private void SliderBattery_ValueChanged(object? sender, EventArgs e)
        {
            if (_updatingSlider) return;
            labelBatteryTitle.Text = $"Battery Charging: {ModeMapping.DisplayName(ModeMapping.FromSlider(sliderBattery.Value))}";
            _batteryDebounce.Stop();
            _batteryDebounce.Start();
        }

        private async Task SetBatteryAsync(BatteryChargeMode mode)
        {
            if (PreviewMode || mode == _batteryMode) return;
            _busyBattery = true;
            try
            {
                if (await CoreHost.Battery.SetModeAsync(mode))
                {
                    VisualiseBattery(mode);
                }
                else
                {
                    if (_batteryMode is { } previous) VisualiseBattery(previous);
                    WithoutAutoHide(() => MessageBox.Show(this, $"Couldn't switch the battery to {ModeMapping.DisplayName(mode)}. Details are in the log.",
                        AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
                }
            }
            finally
            {
                _busyBattery = false;
            }
        }

        private void VisualiseBattery(BatteryChargeMode mode)
        {
            _batteryMode = mode;
            _updatingSlider = true;
            sliderBattery.Value = ModeMapping.ToSlider(mode);
            _updatingSlider = false;
            labelBatteryTitle.Text = $"Battery Charging: {ModeMapping.DisplayName(mode)}";
        }

        // ----------------------------------------------------------------------------- Fn lock + Extra

        private async Task ToggleFnLockAsync()
        {
            if (PreviewMode) return;
            var target = _fnLock != true;
            if (await CoreHost.Toggles.SetAsync(ToggleId.FnLock, target ? "On" : "Off"))
                VisualiseFnLock(target);
            else
                WithoutAutoHide(() => MessageBox.Show(this, "Couldn't change Fn Lock. Details are in the log.",
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
        }

        /// <summary>Called by the Extra window when it changes Fn Lock, so both stay in step.</summary>
        internal void VisualiseFnLock(bool on)
        {
            _fnLock = on;
            buttonFnLock.BackColor = on ? colorStandard : buttonSecond;
            buttonFnLock.ForeColor = on ? Color.White : SystemColors.ControlDark;
        }

        /// <summary>The theme pass resets button colours; re-apply the state-dependent ones.</summary>
        public void ReapplyAccents()
        {
            if (_fnLock is { } on) VisualiseFnLock(on);
            if (CoreHost.IsInitialized && !PreviewMode) ShowLighting();
            VisualiseTopmost();
        }

        // ----------------------------------------------------------------------------- keep on top

        private void SetTopmost(bool on)
        {
            AppConfig.Set(ConfigKeys.Topmost, on);
            Logger.WriteLine($"Keep window on top: {on}");
            ApplyTopmost();
        }

        /// <summary>Applies the saved "keep on top" to this window and its Extra / Fans windows.</summary>
        private void ApplyTopmost()
        {
            var on = AppConfig.Is(ConfigKeys.Topmost);
            TopMost = on;
            foreach (var owned in OwnedForms) owned.TopMost = on;
            VisualiseTopmost();
        }

        private void VisualiseTopmost()
        {
            var on = AppConfig.Is(ConfigKeys.Topmost);
            buttonTopmost.BackColor = on ? colorStandard : buttonSecond;
            buttonTopmost.ForeColor = on ? Color.White : SystemColors.ControlDark;
            buttonTopmost.AccessibleDescription = on ? "On" : "Off";
        }

        private void ToggleExtra()
        {
            if (_extra is null || _extra.IsDisposed)
            {
                _extra = new ExtraForm(this) { PreviewMode = PreviewMode, TopMost = TopMost };
                AddOwnedForm(_extra);
            }

            if (_extra.Visible) _extra.Hide();
            else
            {
                _fansForm?.Hide(); // both open left of the main window
                _extra.Show();
            }
        }

        private void ToggleFans()
        {
            if (_fansForm is null || _fansForm.IsDisposed)
            {
                _fansForm = new FansForm(this) { PreviewMode = PreviewMode, TopMost = TopMost };
                AddOwnedForm(_fansForm);
            }

            if (_fansForm.Visible) _fansForm.Hide();
            else
            {
                _extra?.Hide();
                _fansForm.Show();
            }
        }

        /// <summary>--render-ui: the Fans window, created but not shown.</summary>
        public FansForm CreateFansForRender()
        {
            _fansForm ??= new FansForm(this) { PreviewMode = true };
            AddOwnedForm(_fansForm);
            return _fansForm;
        }

        // ----------------------------------------------------------------------------- sensors

        private void MainForm_VisibleChanged(object? sender, EventArgs e)
        {
            if (!Visible)
            {
                _sensorTimer.Stop();
                return;
            }

            DockToTray();
            if (PreviewMode || !CoreHost.IsInitialized) return;

            // Sensors are polled every 2 s only while the window is visible (G-Helper behaviour).
            _sensorTimer.Start();
            _ = PollSensorsAsync();
            _ = RefreshStateAsync();
        }

        private async Task PollSensorsAsync()
        {
            if (PreviewMode || !CoreHost.IsInitialized) return;
            try
            {
                var r = await CoreHost.Sensors.ReadAsync();
                if (ReferenceEquals(r, SensorReading.Empty)) return; // previous read still running
                ShowSensors(r);
            }
            catch (Exception ex)
            {
                Logger.Error("Sensor poll", ex);
            }
        }

        private void ShowSensors(SensorReading r)
        {
            var cpu = SensorText("CPU", r.CpuTempC, r.CpuFanRpm);
            var gpu = SensorText("GPU", r.GpuTempC, r.GpuFanRpm);

            labelCPUFan.Text = cpu;
            if (_shown.GetValueOrDefault(panelGPU, true) && _caps.Has(Capability.GpuMode))
            {
                labelGPUFan.Text = gpu;
                // The chipset sensor also drives the CPU fan at low steps, so show it (and a mid fan, if any).
                labelMidFan.Text = string.Join("  ", new[]
                {
                    r.PchTempC is { } pch ? $"PCH: {pch}°C" : "",
                    r.MidFanRpm is { } mid ? $"Mid fan: {mid} RPM" : "",
                }.Where(s => s.Length > 0));
            }
            else
            {
                // Like G-Helper: without a GPU section the GPU line moves to the screen title.
                labelGPUFan.Text = "";
                labelMidFan.Text = gpu;
            }

            var b = r.Battery;
            labelBattery.Text = b.Watts switch
            {
                > 0 => $"Charging: {b.Watts:0.0}W",
                < 0 => $"Discharging: {-b.Watts:0.0}W",
                _ => "",
            };
            labelCharge.Text = b.Percent is { } p ? $"Charge: {p}%" : "";

            _sensorTip = string.Join("\n", new[] { cpu, gpu, labelBattery.Text }.Where(s => s.Length > 0));
            RaiseTrayText();
        }

        private static string SensorText(string name, int? temp, int? rpm)
        {
            if (temp is null && rpm is null) return "";
            var text = name + (temp is { } t ? $": {t}°C" : "");
            if (rpm is { } f) text += $"  {f} RPM";
            return text;
        }

        private void RaiseTrayText()
        {
            var modes = string.Join(" · ", new[] { CurrentMode?.ToString(), CurrentGpu?.ToString() }.Where(s => s is not null));
            var text = string.Join("\n", new[] { AppInfo.Name + (modes.Length > 0 ? ": " + modes : ""), _sensorTip }.Where(s => s.Length > 0));
            TrayTextChanged?.Invoke(this, text);
        }

        // ----------------------------------------------------------------------------- preview (--render-ui)

        /// <summary>Sample state for the offscreen render, so active buttons and sensor text can be checked.</summary>
        public void ApplyPreviewState()
        {
            PreviewMode = true;
            VisualiseMode(PerformanceMode.Balanced);
            VisualiseGpu(GpuMode.Standard);
            VisualiseScreen(new ScreenState(165, [60, 165], Auto: true, Overdrive: false));
            VisualiseBattery(BatteryChargeMode.Normal);
            VisualiseFnLock(true);
            ShowLighting(LightingKind.SpectrumZones, PreviewLighting, blanked: false);
            ShowSensors(new SensorReading(52, 45, 2300, 2100, null, new BatteryStatus(87, -18.4, false), PchTempC: 46));
        }

        /// <summary>--render-ui: the Extra window, created but not shown (the caller makes it invisible first).</summary>
        public ExtraForm CreateExtraForRender()
        {
            _extra ??= new ExtraForm(this) { PreviewMode = true };
            AddOwnedForm(_extra);
            return _extra;
        }

        // ----------------------------------------------------------------------------- startup row

        public void SetStartupChecked(bool scheduled)
        {
            checkStartup.CheckedChanged -= CheckStartup_CheckedChanged;
            checkStartup.Checked = scheduled;
            checkStartup.CheckedChanged += CheckStartup_CheckedChanged;
        }

        private void CheckStartup_CheckedChanged(object? sender, EventArgs e) => StartupToggled?.Invoke(this, checkStartup.Checked);

        // ----------------------------------------------------------------------------- layout helpers

        /// <summary>
        /// Spreads the shown buttons evenly across one row, as G-Helper does when it hides a mode.
        /// Uses the control's own visibility flag: Control.Visible reads false while the window is hidden.
        /// </summary>
        private void FitColumns(TableLayoutPanel table)
        {
            var shown = table.Controls.Cast<Control>()
                .Where(c => _shown.GetValueOrDefault(c, true))
                .OrderBy(c => table.GetColumn(c))
                .ToList();

            table.SuspendLayout();
            table.ColumnStyles.Clear();
            table.ColumnCount = Math.Max(1, shown.Count);
            for (var i = 0; i < table.ColumnCount; i++)
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / table.ColumnCount));
            for (var i = 0; i < shown.Count; i++)
                table.SetCellPosition(shown[i], new TableLayoutPanelCellPosition(i, 0));
            table.ResumeLayout(true);
        }

        /// <summary>Sets visibility and remembers it (Control.Visible reads false while the window is hidden).</summary>
        private void Show(bool shown, params Control[] controls)
        {
            foreach (var c in controls)
            {
                c.Visible = shown;
                _shown[c] = shown;
            }
        }

        /// <summary>Runs on the UI thread; services raise their events on thread-pool threads.</summary>
        internal void OnUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
                // Window closing.
            }
        }

        // ----------------------------------------------------------------------------- tray behaviour

        /// <summary>Left click on the tray icon: show docked above the tray, or hide.</summary>
        public void ToggleFromTray()
        {
            if (Visible)
            {
                // The tray click deactivates the window just before this runs. If it was in front a moment ago,
                // the click means "hide"; if another window covered it, bring it to the front instead.
                var wasInFront = ContainsFocus || OwnedForms.Any(f => f.ContainsFocus)
                                 || Environment.TickCount64 - _lastDeactivate < 400;
                if (wasInFront) HideAll();
                else ShowDocked();
                return;
            }

            // With auto-hide on, the tray click itself hides the window first; don't re-open what that click just closed.
            if (Environment.TickCount64 - _lastAutoHide < 300) return;

            ShowDocked();
        }

        /// <summary>Open key / hotkey: hide if the app has focus, otherwise show it above the other windows.</summary>
        public void ToggleFromKey()
        {
            if (Visible && (ContainsFocus || OwnedForms.Any(f => f.ContainsFocus)))
            {
                HideAll();
                return;
            }

            ShowDocked();
            // Windows can refuse focus to a background app (a firmware key is not keyboard input to us):
            // a short TopMost flip still raises the window.
            if (!TopMost)
            {
                TopMost = true;
                TopMost = false;
            }
        }

        public void ShowDocked()
        {
            WindowState = FormWindowState.Normal;
            DockToTray();
            Show();
            DockToTray();
            Activate();
            SetForegroundWindow(Handle);
        }

        public void HideAll()
        {
            foreach (var owned in OwnedForms) owned.Hide();
            Hide();
        }

        /// <summary>Opens a modal dialog without the window hiding itself when it loses focus.</summary>
        public T WithoutAutoHide<T>(Func<T> show)
        {
            _suppressAutoHide = true;
            try { return show(); }
            finally { _suppressAutoHide = false; }
        }

        private void DockToTray()
        {
            var screen = Screen.PrimaryScreen ?? Screen.FromControl(this);
            Left = screen.WorkingArea.Right - 10 - Width;
            Top = IsTaskbarTop() ? screen.WorkingArea.Top + 10 : screen.WorkingArea.Bottom - 10 - Height;
        }

        private async void MainForm_Deactivate(object? sender, EventArgs e) => await AutoHideIfInactiveAsync();

        /// <summary>
        /// Called when this window, Extra or Fans loses focus. With "auto_hide" on (G-Helper behaviour, off by default)
        /// it hides them once focus has left all of them; otherwise it only notes the time for the tray click.
        /// </summary>
        internal async Task AutoHideIfInactiveAsync()
        {
            _lastDeactivate = Environment.TickCount64;
            if (_suppressAutoHide || PreviewMode || !AppConfig.Is(ConfigKeys.AutoHide)) return;
            try
            {
                await Task.Delay(80);
                if (_suppressAutoHide || ContainsFocus || OwnedForms.Any(f => f.ContainsFocus)) return;
                _lastAutoHide = Environment.TickCount64;
                HideAll();
            }
            catch (Exception ex)
            {
                Logger.Error("Auto-hide", ex);
            }
        }

        private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideAll();
            }
        }

        // From G-Helper Program.IsTaskbarTop.
        private static bool IsTaskbarTop()
        {
            var rect = new RECT();
            return GetWindowRect(FindWindow("Shell_TrayWnd", null), ref rect)
                   && rect.Top <= 0 && rect.Right - rect.Left > rect.Bottom - rect.Top;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hWnd, ref RECT lpRect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
    }
}
