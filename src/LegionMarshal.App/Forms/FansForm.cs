// Behaviour adapted from G-Helper (https://github.com/seerge/g-helper, app/Fans.cs), GPL-3.0.
using System.Windows.Forms.DataVisualization.Charting;
using LegionMarshal.App.UI;
using LegionMarshal.Core;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Fans;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LegionMarshal.Core.Tuning;

namespace LegionMarshal.App.Forms
{
    /// <summary>
    /// Fans + Power (Phase 2). Edits the fan curve and power limits of one performance mode; like G-Helper, picking a
    /// mode in the title combo also switches to it. Every edit is saved at once; it reaches the hardware when the
    /// matching "Apply" box is ticked and the edited mode is the active one (and on every later switch to it).
    /// </summary>
    public sealed partial class FansForm : RForm
    {
        private readonly MainForm _main;
        private readonly Dictionary<PowerLimit, (Label value, Slider slider)> _limitRows = new();
        private readonly System.Windows.Forms.Timer _applyDebounce = new() { Interval = 800 };

        private IReadOnlyList<PowerLimitRange> _ranges = [];
        private IReadOnlyList<FanInfo> _fans = [];
        private PerformanceMode _editing = PerformanceMode.Balanced;
        private int[] _curve = FanCurve.Default;
        private bool _loading;
        /// <summary>Leading steps shown as one "idle" point (at least 1); see <see cref="FanCurve.IdleSteps"/>.</summary>
        private int _idleSteps = 1;
        private int _dragIndex = -1;
        private int _dragStartLevel;
        private int[] _dragStartCurve = FanCurve.Default;
        private readonly System.Windows.Forms.Timer _gpuDebounce = new() { Interval = 800 };
        private readonly System.Windows.Forms.Timer _uvDebounce = new() { Interval = 800 };
        private readonly System.Windows.Forms.Timer _uvTick = new() { Interval = 1000 };
        private GpuTuningRanges? _gpuRanges;
        private UndervoltStatus _uvStatus = new(UndervoltAvailability.NotIntel, "");
        private UndervoltProfile? _uvProfile;
        private (Label value, Slider slider)? _gpuCore, _gpuMemory, _gpuLimit, _uvCore, _uvCache;
        private string _gpuResult = "";
        private string _uvResult = "";
        private int _tab;

        public bool PreviewMode { get; set; }

        public FansForm(MainForm main)
        {
            _main = main;
            InitializeComponent();

            foreach (var chart in new[] { chartCPU, chartGPU })
            {
                chart.MouseDown += Chart_MouseDown;
                chart.MouseMove += Chart_MouseMove;
                chart.MouseUp += Chart_MouseUp;
                chart.MouseLeave += (_, _) => { if (_dragIndex < 0) labelTip.Visible = false; };
            }

            comboModes.SelectedIndexChanged += async (_, _) => await ComboModes_ChangedAsync();
            checkApplyFans.CheckedChanged += (_, _) => OnEdit(() => FanProfiles.SetApplyFans(_editing, checkApplyFans.Checked));
            checkApplyPower.CheckedChanged += (_, _) => OnEdit(() => FanProfiles.SetApplyPower(_editing, checkApplyPower.Checked));
            checkNative.CheckedChanged += (_, _) => OnEdit(() => { FanProfiles.SetUseNative(_editing, checkNative.Checked); ShowNativeNote(); });
            buttonReset.Click += async (_, _) => await ResetProfileAsync();
            buttonResetAll.Click += async (_, _) => await ResetAllAsync();
            buttonProbes.Click += (_, _) => ShowProbeMenu();
            InitTuningEvents();
            _applyDebounce.Tick += async (_, _) =>
            {
                _applyDebounce.Stop();
                await ApplyNowAsync();
            };

            toolTip.SetToolTip(checkApplyFans, "Write this curve whenever this mode is active.");
            toolTip.SetToolTip(checkApplyPower, "Write these limits whenever this mode is active.");
            toolTip.SetToolTip(buttonReset, "This mode: default fan curve (firmware), firmware limits, stock GPU clocks and voltages, nothing applied.");

            InitTheme(true);

            Shown += (_, _) => PositionNextToMain();
            VisibleChanged += async (_, _) =>
            {
                if (!Visible)
                {
                    _uvTick.Stop();
                    return;
                }
                PositionNextToMain();
                if (!PreviewMode) await LoadAsync(CoreHost.PowerModes.Current ?? PerformanceMode.Balanced);
            };
            Deactivate += async (_, _) => await _main.AutoHideIfInactiveAsync();

            if (CoreHost.IsInitialized && !PreviewMode)
                CoreHost.Fans.GuardChanged += (_, _) => OnUi(ShowGuard);
        }

        /// <summary>G-Helper FormPosition: left of the main window, bottoms aligned when taller.</summary>
        private void PositionNextToMain()
        {
            var work = Screen.FromControl(_main).WorkingArea;
            Top = Height > _main.Height ? Math.Max(work.Top, _main.Top + _main.Height - Height) : _main.Top;
            Left = Math.Max(work.Left, _main.Left - Width - 5);
        }

        /// <summary>The main window reports a mode change (click, Fn+Q, tray): follow it like G-Helper's combo.</summary>
        public void OnModeChanged(PerformanceMode mode)
        {
            if (!Visible || PreviewMode || mode == _editing) return;
            _ = LoadAsync(mode);
        }

        // ------------------------------------------------------------------------------------------ load

        private async Task LoadAsync(PerformanceMode mode)
        {
            _ranges = await CoreHost.Fans.GetRangesAsync();
            _fans = await CoreHost.Fans.GetFansAsync();
            var profile = await CoreHost.Fans.LoadProfileAsync(mode);
            ShowProfile(profile, _main.AvailableModes.Count > 0 ? _main.AvailableModes : [mode]);
            _uvStatus = CoreHost.Undervolt.GetStatus();
            _gpuRanges = await CoreHost.GpuTuning.GetRangesAsync();
            ShowTuning(GpuTuning.Load(mode), UndervoltProfiles.Load(mode));
        }

        private void ShowProfile(FanProfile profile, IReadOnlyList<PerformanceMode> modes)
        {
            _loading = true;
            try
            {
                _editing = profile.Mode;
                _idleSteps = Math.Max(1, FanCurve.IdleSteps(_fans));
                _curve = FanCurve.FlattenIdle(profile.Curve, _idleSteps);

                comboModes.Items.Clear();
                foreach (var m in modes) comboModes.Items.Add(ModeMapping.DisplayName(m));
                comboModes.Tag = modes;
                comboModes.SelectedIndex = Math.Max(0, modes.ToList().IndexOf(profile.Mode));

                SetupChart(chartCPU, _fans.FirstOrDefault(f => f.FanId == 1) ?? _fans.FirstOrDefault());
                SetupChart(chartGPU, _fans.FirstOrDefault(f => f.FanId == 2) ?? _fans.LastOrDefault());
                chartGPU.Visible = _fans.Count > 1 || PreviewMode;
                ShowCurve();

                BuildLimitRows(profile);
                checkApplyFans.Checked = profile.ApplyFans;
                checkApplyPower.Checked = profile.ApplyPower;
                panelApplyPower.Visible = panelTitleCPU.Visible = _ranges.Count > 0;

                var native = profile.Mode != PerformanceMode.Custom;
                panelTitleProfile.Visible = panelProfile.Visible = native;
                checkNative.Text = $"Use native mode (stay in firmware {ModeMapping.DisplayName(profile.Mode)})";
                checkNative.Checked = profile.UseNativeMode;
                ShowNativeNote();
                ShowGuard();
                labelFansResult.Text = "";
            }
            finally
            {
                _loading = false;
            }
        }

        private void BuildLimitRows(FanProfile profile)
        {
            panelLimits.SuspendLayout();
            foreach (Control c in panelLimits.Controls.Cast<Control>().ToList()) c.Dispose();
            panelLimits.Controls.Clear();
            _limitRows.Clear();

            // Dock = Top stacks the last added on top: add in reverse.
            foreach (var range in _ranges.Reverse())
            {
                var value = profile.Limits.TryGetValue(range.Id, out var v) ? v : range.DefaultFor(profile.Mode);
                // Built at run time, after the form was DPI-scaled: sizes are in 192-DPI units like the designer, scaled here.
                var row = new Panel { Dock = DockStyle.Top, Size = new Size(S(520), S(84)), Padding = new Padding(0) };
                var left = new Label { AutoSize = true, Location = new Point(S(10), S(6)), Text = range.Name };
                var right = new Label
                {
                    Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                    Location = new Point(S(338), S(6)),
                    Size = new Size(S(176), S(36)),
                    Anchor = AnchorStyles.Top | AnchorStyles.Right,
                    TextAlign = ContentAlignment.TopRight,
                };
                var slider = new Slider
                {
                    Location = new Point(S(6), S(42)),
                    Size = new Size(S(508), S(40)),
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    Min = range.Min,
                    Max = range.Max,
                    Step = Math.Max(1, range.Step),
                    TabStop = true,
                };
                slider.Value = value;
                slider.borderColor = buttonMain;
                toolTip.SetToolTip(slider, $"{range.Min}-{range.Max} {range.Unit}, firmware default in {ModeMapping.DisplayName(profile.Mode)}: {range.DefaultFor(profile.Mode)} {range.Unit}");

                var id = range.Id;
                slider.ValueChanged += (_, _) =>
                {
                    ShowLimitValue(id);
                    OnEdit(() => FanProfiles.SaveLimit(_editing, id, slider.Value), power: true);
                };

                row.Controls.Add(slider);
                row.Controls.Add(right);
                row.Controls.Add(left);
                panelLimits.Controls.Add(row);
                _limitRows[id] = (right, slider);
                ShowLimitValue(id);
            }
            panelLimits.ResumeLayout(true);
            InitTheme();
        }

        private int S(int designUnits) => (int)Math.Round(designUnits * DeviceDpi / 192f);

        private void ShowLimitValue(PowerLimit id)
        {
            if (!_limitRows.TryGetValue(id, out var row)) return;
            row.value.Text = $"{row.slider.Value}{(PowerLimits.Unit(id) == "W" ? "W" : "°C")}";
        }

        private void ShowNativeNote()
        {
            var probe = FanProbeService.LastResult(ProbeKind.NativeOverride);
            var proven = probe == "kept";
            labelNative.Text = checkNative.Checked
                ? (proven
                    ? "Curve and limits are written on top of the firmware mode (probe A: kept)."
                    : probe is null
                        ? "Curve and limits are written on top of the firmware mode, which may ignore the curve (probe A hasn't run yet)."
                        : "The firmware runs its own fan curve and may stop the fans when cool. Your fan curve has no effect.")
                : "Runs as Custom underneath, so the LED shows Custom." + " GPU cTGP stays at the Custom value.";
        }

        private void ShowGuard()
        {
            if (PreviewMode || !CoreHost.IsInitialized)
            {
                labelGuard.Text = "Fan safety guard: watching (CPU 95°C, GPU 85°C, PCH 80°C)";
                return;
            }
            var fans = CoreHost.Fans;
            labelGuard.Text = fans.GuardEngaged ? "Fan safety guard ENGAGED: fans at full speed until it cools down"
                : fans.GuardWatching ? "Fan safety guard: watching (CPU 95°C, GPU 85°C, PCH 80°C)"
                : "Fan safety guard: idle (no curve below the firmware default)";
            labelGuard.ForeColor = fans.GuardEngaged ? colorTurbo : foreMain;
        }

        // ------------------------------------------------------------------------------------------ edits

        /// <summary>Saves an edit and, if the edited mode is active, re-applies it after a short pause.</summary>
        private void OnEdit(Action save, bool power = false)
        {
            if (_loading || PreviewMode) return;
            save();
            if (power && !checkApplyPower.Checked) return; // saved for later: limits are only written when ticked
            if (CoreHost.PowerModes.Current != _editing) return;
            labelFansResult.Text = "Applying...";
            _applyDebounce.Stop();
            _applyDebounce.Start();
        }


        private async Task ApplyNowAsync()
        {
            var result = await CoreHost.PowerModes.ReapplyAsync("Fans + Power");
            labelFansResult.Text = result == ModeChangeResult.Ok
                ? $"Applied to {ModeMapping.DisplayName(_editing)} at {DateTime.Now:HH:mm:ss}"
                : "Some values were not written. Details are in the log.";
            ShowGuard();
        }

        private async Task ComboModes_ChangedAsync()
        {
            if (_loading || PreviewMode || comboModes.Tag is not IReadOnlyList<PerformanceMode> modes || comboModes.SelectedIndex < 0) return;
            var mode = modes[comboModes.SelectedIndex];
            if (mode == _editing) return;
            await LoadAsync(mode);
            await _main.RequestModeAsync(mode); // G-Helper: the combo also switches the mode
        }

        private async Task ResetProfileAsync()
        {
            if (PreviewMode) return;
            FanProfiles.Reset(_editing);
            ResetTuning(_editing);
            Logger.WriteLine($"Fans + Power: {_editing} reset to firmware defaults (curve, limits, GPU clocks, undervolt)");
            var wasActive = CoreHost.PowerModes.Current == _editing;
            await LoadAsync(_editing);
            if (wasActive)
            {
                await ApplyNowAsync();
                await ApplyTuningIfActiveAsync();
            }
        }

        private async Task ResetAllAsync()
        {
            if (PreviewMode) return;
            var answer = _main.WithoutAutoHide(() => MessageBox.Show(this,
                "Reset fan curves, power limits, GPU clocks and undervolt of every mode to the defaults?", AppInfo.Name,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question));
            if (answer != DialogResult.OK) return;

            foreach (var mode in Enum.GetValues<PerformanceMode>())
            {
                FanProfiles.Reset(mode);
                ResetTuning(mode);
            }
            Logger.WriteLine("Fans + Power: all profiles reset to firmware defaults (curves, limits, GPU clocks, undervolt)");
            await LoadAsync(_editing);
            if (CoreHost.PowerModes.Current is not null)
            {
                await ApplyNowAsync();
                await ApplyTuningIfActiveAsync();
            }
        }

        // ------------------------------------------------------------------------------------------ probes

        private void ShowProbeMenu()
        {
            var menu = new ContextMenuStrip { ShowImageMargin = false };
            Add(ProbeKind.NativeOverride, "A: does the firmware keep our fan table in its own modes?");
            Add(ProbeKind.FanZero, "Fan level 0: stop, clamp or reject? (in Custom)");
            Add(ProbeKind.FanStart, "What starts the fans at idle: CPU or chipset? (in Custom)");
            Add(ProbeKind.Fsid, "Separate CPU / GPU fan tables (FSID 1 and 2)?");
            menu.Items.Add(new ToolStripSeparator());
            AddTuningProbes(menu);
            menu.BackColor = BackColor;
            menu.ForeColor = ForeColor;
            menu.Show(buttonProbes, new Point(0, buttonProbes.Height));

            void Add(ProbeKind kind, string text)
            {
                var last = FanProbeService.LastResult(kind);
                var item = new ToolStripMenuItem($"{text}  [{last ?? "not run"}]");
                item.Click += async (_, _) => await RunProbeAsync(kind);
                menu.Items.Add(item);
            }
        }

        private async Task RunProbeAsync(ProbeKind kind)
        {
            var what = kind switch
            {
                ProbeKind.NativeOverride => "Select Silent, Balanced or Turbo first. The probe writes a fan table that is never below the " +
                                            "firmware default (fans get louder for about 30 s), watches whether the firmware keeps it, then writes the default table back.",
                ProbeKind.FanZero => "Select Custom first and let the laptop idle (below 60°C). The probe asks for fan level 0 at idle " +
                                     "temperatures for 16 s, stops at once if anything warms up to 70°C, then puts the previous table back.",
                ProbeKind.FanStart => "Needs firmware Custom: select Custom, or untick \"Use native mode\" for a mode with a fan curve. Start with a cool, idle " +
                                      "laptop and leave it alone. The probe turns the fans off at idle, warms the CPU a little with a light load and waits " +
                                      "for the fans to start. It takes up to 10 minutes, stops at 70°C and then puts the previous table back.",
                _ => "The probe writes the louder-only table addressed to FSID 1, then FSID 2, and watches which fan speeds up. " +
                     "The previous table (FSID 0) is put back between and after.",
            };
            var answer = _main.WithoutAutoHide(() => MessageBox.Show(this, what + "\n\nRun the probe now?", AppInfo.Name,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Information));
            if (answer != DialogResult.OK) return;

            Enabled = false;
            try
            {
                var progress = new Progress<string>(s => labelFansResult.Text = s);
                var result = await CoreHost.Probes.RunAsync(kind, progress);
                labelFansResult.Text = $"Probe {kind}: {result.Verdict}";
                _main.WithoutAutoHide(() => MessageBox.Show(this, $"Probe {kind}: {result.Verdict}\n\n{result.Details}\n\n" +
                    "The result is in the log and the diagnostics report.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information));
                ShowNativeNote();
            }
            finally
            {
                Enabled = true;
            }
        }

        // ------------------------------------------------------------------------------------------ charts

        private void SetupChart(Chart chart, FanInfo? fan)
        {
            var area = chart.ChartAreas[0];
            area.AxisX.Minimum = 0.5;
            area.AxisX.Maximum = PointCount + 0.5;
            area.AxisX.Interval = 1;
            area.AxisY.Minimum = 0;
            area.AxisY.Maximum = FanCurve.MaxLevel;
            area.AxisY.Interval = 2;

            var axisFont = new Font("Segoe UI", 7.5F);
            area.AxisX.LabelStyle.Font = axisFont;
            area.AxisY.LabelStyle.Font = axisFont;

            area.AxisX.CustomLabels.Clear();
            for (var p = 0; p < PointCount; p++)
                area.AxisX.CustomLabels.Add(p + 0.5, p + 1.5, PointLabel(fan, p));

            area.AxisY.CustomLabels.Clear();
            for (var level = 0; level <= FanCurve.MaxLevel; level += 2)
                area.AxisY.CustomLabels.Add(level - 1, level + 1, fan is null ? $"L{level}" : $"{fan.RpmFor(level)}");

            chart.Titles[0].Text = fan is null ? "Fan" : $"{fan.Name} fan, RPM / {fan.Primary.Name} temperature";
            chart.Titles[0].Font = new Font("Segoe UI", 8.5F);

            var series = chart.Series[0];
            series.ChartType = SeriesChartType.Line;
            series.MarkerStyle = MarkerStyle.Circle;
            series.MarkerSize = 10;
            series.BorderWidth = 2;
            series.Color = colorStandard;
            chart.Tag = fan;
        }

        /// <summary>Points on the chart: the idle steps count as one.</summary>
        private int PointCount => FanCurve.Points - _idleSteps + 1;

        /// <summary>The table step (0-based) behind a chart point; point 0 stands for all idle steps.</summary>
        private int StepOf(int point) => point == 0 ? 0 : point + _idleSteps - 1;

        /// <summary>
        /// "&lt;65°" for the idle point, then the temperature of each step. A step this sensor skips, because the next one
        /// has the same temperature (GPU step 5), shows "–".
        /// </summary>
        private string PointLabel(FanInfo? fan, int point)
        {
            if (fan is null) return "·";
            var step = StepOf(point);
            var temp = fan.Temps[step];
            if (temp is null) return "–";
            if (point == 0 && _idleSteps > 1) return $"<{temp}°";
            return step + 1 < FanCurve.Points && fan.Temps[step + 1] == temp ? "–" : $"{temp}°";
        }

        private void ShowCurve()
        {
            foreach (var chart in new[] { chartCPU, chartGPU })
            {
                var series = chart.Series[0];
                series.Points.Clear();
                for (var p = 0; p < PointCount; p++)
                    series.Points.AddXY(p + 1, _curve[StepOf(p)]);
            }
        }

        private void Chart_MouseDown(object? sender, MouseEventArgs e)
        {
            if (sender is not Chart chart || e.Button != MouseButtons.Left || PreviewMode) return;
            if (!TryAxisValues(chart, e, out var x, out var y)) return;
            _dragIndex = StepOf(Math.Clamp((int)Math.Round(x) - 1, 0, PointCount - 1));
            _dragStartLevel = (int)Math.Round(y);
            _dragStartCurve = _curve.ToArray();
            Chart_MouseMove(sender, e);
        }

        private void Chart_MouseMove(object? sender, MouseEventArgs e)
        {
            if (sender is not Chart chart || !TryAxisValues(chart, e, out var x, out var y)) return;
            var fan = chart.Tag as FanInfo;

            if (_dragIndex >= 0 && e.Button.HasFlag(MouseButtons.Left))
            {
                var level = Math.Clamp((int)Math.Round(y), 0, FanCurve.MaxLevel);
                var curve = ModifierKeys.HasFlag(Keys.Shift)
                    ? FanCurve.Shift(_dragStartCurve, level - _dragStartLevel)
                    : FanCurve.SetPoint(_dragStartCurve, _dragIndex, level);
                _curve = FanCurve.FlattenIdle(curve, _idleSteps);
                ShowCurve();
            }

            var point = Math.Clamp((int)Math.Round(x) - 1, 0, PointCount - 1);
            if (_dragIndex >= 0) point = Math.Max(0, _dragIndex - _idleSteps + 1);
            var lvl = _curve[StepOf(point)];
            var label = PointLabel(fan, point);
            labelTip.Text = fan is null ? $"Level {lvl}"
                : (label == "–" ? $"Not used by the {fan.Name} fan" : $"{fan.Primary.Name} {label}") + $": {fan.RpmFor(lvl)} RPM";
            var pos = panelFans.PointToClient(chart.PointToScreen(e.Location));
            labelTip.Location = new Point(Math.Min(panelFans.Width - labelTip.Width - 10, pos.X + 12), Math.Max(0, pos.Y - labelTip.Height - 6));
            labelTip.Visible = true;
            labelTip.BringToFront();
        }

        private void Chart_MouseUp(object? sender, MouseEventArgs e)
        {
            if (_dragIndex < 0) return;
            _dragIndex = -1;
            if (_curve.SequenceEqual(_dragStartCurve)) return;
            Logger.WriteLine($"Fans + Power: {_editing} curve edited to [{FanCurve.Format(_curve)}]");
            OnEdit(() => FanProfiles.SaveCurve(_editing, _curve));
        }

        private static bool TryAxisValues(Chart chart, MouseEventArgs e, out double x, out double y)
        {
            x = y = 0;
            try
            {
                var area = chart.ChartAreas[0];
                x = area.AxisX.PixelPositionToValue(e.X);
                y = area.AxisY.PixelPositionToValue(e.Y);
                return !double.IsNaN(x) && !double.IsNaN(y);
            }
            catch
            {
                return false; // chart not laid out yet
            }
        }

        private void OnUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        // ------------------------------------------------------------------------------------------ preview (--render-ui)

        /// <summary>Offline sample (16IAX10 firmware data) for the render: no hardware access.</summary>
        public void ApplyPreviewState(IReadOnlyList<PowerLimitRange> ranges, IReadOnlyList<FanInfo> fans)
        {
            PreviewMode = true;
            _ranges = ranges;
            _fans = fans;
            var limits = ranges.ToDictionary(r => r.Id, r => r.DefaultFor(PerformanceMode.Turbo));
            ShowProfile(new FanProfile(PerformanceMode.Turbo, [0, 1, 2, 3, 4, 6, 7, 8, 10, 10], true, false, limits, false),
                [PerformanceMode.Silent, PerformanceMode.Balanced, PerformanceMode.Turbo, PerformanceMode.Extreme, PerformanceMode.Custom]);
            labelFansResult.Text = "Applied to Turbo at 12:00:00";
            ApplyTuningPreview();
        }
    }
}
