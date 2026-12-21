// Behaviour adapted from G-Helper (https://github.com/seerge/g-helper, app/Fans.cs: ToggleNavigation, InitGPU, InitUV), GPL-3.0.
using LegionMarshal.App.UI;
using LegionMarshal.Core;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using LegionMarshal.Core.Tuning;

namespace LegionMarshal.App.Forms
{
    /// <summary>
    /// Phase 3 tabs of the Fans + Power window: GPU (NVIDIA clock offsets and clock limit) and Advanced (Intel
    /// undervolt), per performance mode like the curve and limits. Each tab is hidden when unsupported (Eco / no NVIDIA;
    /// not Intel / no PawnIO). A BIOS voltage lock keeps the tab and explains itself. The UI only calls Core services.
    /// </summary>
    public sealed partial class FansForm
    {
        private void InitTuningEvents()
        {
            buttonNavCPU.BorderColor = colorStandard;
            buttonNavGPU.BorderColor = colorTurbo;
            buttonNavAdvanced.BorderColor = Color.Gray;
            buttonNavCPU.Click += (_, _) => ShowTab(0);
            buttonNavGPU.Click += (_, _) => ShowTab(1);
            buttonNavAdvanced.Click += (_, _) => ShowTab(2);

            checkApplyGpu.CheckedChanged += (_, _) => OnGpuEdit(() => GpuTuning.SetApply(_editing, checkApplyGpu.Checked), always: true);
            checkApplyUV.CheckedChanged += (_, _) => OnUvEdit(() => UndervoltProfiles.SetApply(_editing, checkApplyUV.Checked), always: true);
            buttonUVReset.Click += async (_, _) => await ResetUndervoltAsync();
            buttonUVProbe.Click += async (_, _) => await RunTuningProbeAsync(undervolt: true);

            _gpuDebounce.Tick += async (_, _) =>
            {
                _gpuDebounce.Stop();
                await ApplyGpuNowAsync();
            };
            _uvDebounce.Tick += async (_, _) =>
            {
                _uvDebounce.Stop();
                await ApplyUvNowAsync();
            };
            _uvTick.Tick += (_, _) => ShowUvStatus();

            toolTip.SetToolTip(checkApplyGpu, "Write these clocks whenever this mode is active (and the dGPU is on).");
            toolTip.SetToolTip(checkApplyUV, "Write this undervolt whenever this mode is active. New values become persistent after 30 s without a crash.");
            toolTip.SetToolTip(buttonUVReset, "0 mV on core and cache now, and untick Apply Undervolt in every mode.");

            if (CoreHost.IsInitialized)
            {
                CoreHost.Undervolt.StateChanged += (_, _) => OnUi(async () =>
                {
                    // The BIOS lock can show up at the first write: redraw the tab with the explanation.
                    if (!PreviewMode && Visible && CoreHost.Undervolt.GetStatus().Availability != _uvStatus.Availability)
                    {
                        await LoadAsync(_editing);
                        return;
                    }
                    if (!PreviewMode && Visible) _uvProfile = UndervoltProfiles.Load(_editing);
                    ShowUvStatus();
                });
                CoreHost.GpuTuning.StateChanged += (_, _) => OnUi(ShowGpuNote);
            }
        }

        /// <summary>G-Helper ToggleNavigation: 0 = CPU (power limits), 1 = GPU, 2 = Advanced (undervolt).</summary>
        public void ShowTab(int index)
        {
            _tab = index;
            SuspendLayout();
            buttonNavCPU.Activated = index == 0;
            buttonNavGPU.Activated = index == 1;
            buttonNavAdvanced.Activated = index == 2;
            panelPower.Visible = index == 0;
            panelGPU.Visible = index == 1;
            panelAdvanced.Visible = index == 2;
            ResumeLayout(false);
            PerformLayout();
        }

        private void ShowTuning(GpuProfile gpu, UndervoltProfile uv)
        {
            _loading = true;
            try
            {
                _uvProfile = uv;
                var gpuVisible = _gpuRanges is { } r && (r.OffsetsSupported || r.MaxClockSupported);
                var uvVisible = _uvStatus.Visible;
                buttonNavGPU.Visible = gpuVisible;
                buttonNavAdvanced.Visible = uvVisible;
                panelNav.Visible = gpuVisible || uvVisible;

                BuildGpuRows(gpu.Clocks);
                checkApplyGpu.Checked = gpu.Apply;
                labelGPUTitle.Text = _gpuRanges?.GpuName.Replace("NVIDIA GeForce ", "") ?? "GPU Settings";

                BuildUvRows(uv.Values);
                checkApplyUV.Checked = uv.Apply;
                checkApplyUV.Enabled = _uvStatus.CanApply;
                buttonUVProbe.Visible = !_uvStatus.CanApply;
                labelUVTitle.Text = CpuInfo.Name.Length > 0 ? $"Undervolting ({ShortCpuName(CpuInfo.Name)})" : "Undervolting";

                _gpuResult = _uvResult = "";
                if ((_tab == 1 && !gpuVisible) || (_tab == 2 && !uvVisible)) _tab = 0;
                ShowTab(_tab);
                ShowGpuNote();
                ShowUvStatus();
            }
            finally
            {
                _loading = false;
            }
        }

        private static string ShortCpuName(string name) => name.Replace("Intel(R) ", "").Replace("Core(TM) ", "").Replace(" Processor", "").Trim();

        // ------------------------------------------------------------------------------------------ rows

        private static void ClearRows(Panel panel)
        {
            foreach (Control c in panel.Controls.Cast<Control>().ToList()) c.Dispose();
            panel.Controls.Clear();
        }

        /// <summary>One G-Helper slider row (title left, value right, slider below). Rows are added bottom-up (Dock = Top).</summary>
        private (Label value, Slider slider) AddSliderRow(Panel parent, string title, int min, int max, int step, int value,
            Func<int, string> format, string tip, Action onChange)
        {
            var row = new Panel { Dock = DockStyle.Top, Size = new Size(S(520), S(84)), Padding = new Padding(0) };
            var left = new Label { AutoSize = true, Location = new Point(S(10), S(6)), Text = title };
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
                Min = min,
                Max = max,
                Step = step,
                TabStop = true,
            };
            slider.Value = Math.Clamp(value, min, max);
            slider.borderColor = buttonMain;
            right.Text = format(slider.Value);
            toolTip.SetToolTip(slider, tip);
            slider.ValueChanged += (_, _) =>
            {
                right.Text = format(slider.Value);
                onChange();
            };

            row.Controls.Add(slider);
            row.Controls.Add(right);
            row.Controls.Add(left);
            parent.Controls.Add(row);
            return (right, slider);
        }

        private static string Mhz(int v) => $"{v:+0;-0;0} MHz";

        private void BuildGpuRows(GpuClocks clocks)
        {
            panelGpuRows.SuspendLayout();
            ClearRows(panelGpuRows);
            _gpuCore = _gpuMemory = _gpuLimit = null;
            if (_gpuRanges is { } r)
            {
                if (r.MaxClockSupported)
                    _gpuLimit = AddSliderRow(panelGpuRows, "Core Clock Limit", GpuTuning.MinClockLimit, GpuTuning.MaxClockLimit, GpuTuning.Step,
                        clocks.MaxClockMhz == 0 ? GpuTuning.MaxClockLimit : clocks.MaxClockMhz,
                        v => v >= GpuTuning.MaxClockLimit ? "Default" : $"{v} MHz",
                        "Upper limit for the GPU core clock (nvidia-smi -lgc). Far right = driver default.", SaveGpu);
                if (r.Memory.IsAdjustable)
                    _gpuMemory = AddSliderRow(panelGpuRows, "Memory Clock Offset", r.Memory.Min, r.Memory.Max, GpuTuning.Step,
                        r.Memory.Clamp(clocks.MemoryMhz), Mhz,
                        $"Offset added to the memory clock. Driver allows {r.DriverMemory}; offered {r.Memory} (config min_gpu_memory / max_gpu_memory).", SaveGpu);
                if (r.Core.IsAdjustable)
                    _gpuCore = AddSliderRow(panelGpuRows, "Core Clock Offset", r.Core.Min, r.Core.Max, GpuTuning.Step,
                        r.Core.Clamp(clocks.CoreMhz), Mhz,
                        $"Offset added to the boost clocks. Driver allows {r.DriverCore}; offered {r.Core} (config min_gpu_core / max_gpu_core).", SaveGpu);
            }
            panelGpuRows.ResumeLayout(true);
            InitTheme();
        }

        private void BuildUvRows(UndervoltValues values)
        {
            panelUvRows.SuspendLayout();
            ClearRows(panelUvRows);
            static string Mv(int v) => v == 0 ? "0 mV (stock)" : $"{v} mV";
            const string tip = "Voltage offset, 0 to -150 mV. Intel applies core and cache together on most CPUs: keep them equal unless you know better.";
            _uvCache = AddSliderRow(panelUvRows, "CPU Cache (ring) Offset", UndervoltLimits.Min, UndervoltLimits.Max, 5, values.CacheMv, Mv, tip, SaveUv);
            _uvCore = AddSliderRow(panelUvRows, "CPU Core Offset", UndervoltLimits.Min, UndervoltLimits.Max, 5, values.CoreMv, Mv, tip, SaveUv);
            _uvCore.Value.slider.Enabled = _uvCache.Value.slider.Enabled = _uvStatus.CanApply || PreviewMode;
            panelUvRows.ResumeLayout(true);
            InitTheme();
        }

        // ------------------------------------------------------------------------------------------ GPU edits

        private void SaveGpu()
        {
            var limit = _gpuLimit?.slider.Value ?? GpuTuning.MaxClockLimit;
            var clocks = new GpuClocks(_gpuCore?.slider.Value ?? 0, _gpuMemory?.slider.Value ?? 0, limit >= GpuTuning.MaxClockLimit ? 0 : limit);
            OnGpuEdit(() => GpuTuning.Save(_editing, GpuTuning.Normalize(clocks, _gpuRanges)));
        }

        private void OnGpuEdit(Action save, bool always = false)
        {
            if (_loading || PreviewMode) return;
            save();
            if (!always && !checkApplyGpu.Checked) return;
            if (CoreHost.PowerModes.Current != _editing)
            {
                _gpuResult = $"Saved. Written when {ModeMapping.DisplayName(_editing)} is active.";
                ShowGpuNote();
                return;
            }
            _gpuResult = "Applying...";
            ShowGpuNote();
            _gpuDebounce.Stop();
            _gpuDebounce.Start();
        }

        private async Task ApplyGpuNowAsync()
        {
            var ok = await CoreHost.GpuTuning.ApplyEditedAsync(_editing);
            _gpuResult = ok ? $"Applied to {ModeMapping.DisplayName(_editing)} at {DateTime.Now:HH:mm:ss}"
                : CoreHost.GpuTuning.Deferred ? "The dGPU is off: written when it comes back."
                : "Not everything was written. Details are in the log.";
            ShowGpuNote();
        }

        private void ShowGpuNote()
        {
            var r = _gpuRanges;
            var text = "Per mode, like the fan curve. Offsets apply to the P0 (3D) state" +
                       (r is { MaxClockSupported: true } ? "; the clock limit uses nvidia-smi." : ".") +
                       " Written only while the dGPU is on; never in Eco.";
            labelGpuNote.Text = string.IsNullOrEmpty(_gpuResult) ? text : $"{_gpuResult}\n{text}";
        }

        // ------------------------------------------------------------------------------------------ undervolt edits

        private void SaveUv()
        {
            var values = new UndervoltValues(_uvCore?.slider.Value ?? 0, _uvCache?.slider.Value ?? 0);
            OnUvEdit(() => UndervoltProfiles.SaveValues(_editing, values));
        }

        private void OnUvEdit(Action save, bool always = false)
        {
            if (_loading || PreviewMode) return;
            save();
            _uvProfile = UndervoltProfiles.Load(_editing);
            if (!always && !checkApplyUV.Checked)
            {
                ShowUvStatus();
                return;
            }
            if (CoreHost.PowerModes.Current != _editing)
            {
                _uvResult = $"Saved. Written when {ModeMapping.DisplayName(_editing)} is active.";
                ShowUvStatus();
                return;
            }
            _uvResult = "Applying...";
            ShowUvStatus();
            _uvDebounce.Stop();
            _uvDebounce.Start();
        }

        private async Task ApplyUvNowAsync()
        {
            var ok = await CoreHost.Undervolt.ApplyEditedAsync(_editing);
            _uvResult = ok ? $"Written at {DateTime.Now:HH:mm:ss} (read back OK)." : "Not written or not read back as expected. Details are in the log.";
            _uvProfile = UndervoltProfiles.Load(_editing);
            ShowUvStatus();
        }

        private void ShowUvStatus()
        {
            if (!_uvStatus.CanApply && !PreviewMode)
            {
                labelUVStatus.Text = _uvStatus.Message;
                _uvTick.Stop();
                return;
            }

            var lines = new List<string>();
            if (!string.IsNullOrEmpty(_uvResult)) lines.Add(_uvResult);

            var mode = ModeMapping.DisplayName(_editing);
            var trial = PreviewMode || !CoreHost.IsInitialized ? null : CoreHost.Undervolt.Trial;
            if (trial is { } t && t.Mode == _editing)
            {
                var left = Math.Max(0, (int)Math.Ceiling((UndervoltSafety.TrialPeriod - (DateTime.UtcNow - t.StartedUtc)).TotalSeconds));
                lines.Add($"Testing {t.Values}: becomes persistent in {left} s. If the laptop crashes before that, the next start resets to stock.");
                if (Visible && !_uvTick.Enabled) _uvTick.Start();
            }
            else
            {
                _uvTick.Stop();
                lines.Add(_uvProfile?.Confirmed is { } c
                    ? $"Confirmed for {mode} (ran 30 s without a crash): {c}."
                    : $"No confirmed undervolt for {mode} yet.");
            }

            var applied = PreviewMode || !CoreHost.IsInitialized ? null : CoreHost.Undervolt.Applied;
            if (applied is not null) lines.Add($"Written this session: {applied}.");
            labelUVStatus.Text = string.Join("\n", lines);
        }

        private async Task ResetUndervoltAsync()
        {
            if (PreviewMode) return;
            var ok = await CoreHost.Undervolt.ResetToStockAsync();
            await LoadAsync(_editing);
            _uvResult = ok ? $"Stock voltages written at {DateTime.Now:HH:mm:ss}; Apply unticked in every mode." : "Reset not confirmed by the read-back. Details are in the log.";
            ShowUvStatus();
        }

        // ------------------------------------------------------------------------------------------ probes

        private void AddTuningProbes(ContextMenuStrip menu)
        {
            if (CpuInfo.Vendor == CpuVendor.Intel)
                Add($"Intel undervolt lock (OC mailbox 0x150)  [{UndervoltService.LastProbe ?? "not run"}]", () => RunTuningProbeAsync(undervolt: true));
            Add($"NVIDIA clock offset ranges (read-only)  [{GpuTuningService.LastProbe ?? "not run"}]", () => RunTuningProbeAsync(undervolt: false));

            void Add(string text, Func<Task> run)
            {
                var item = new ToolStripMenuItem(text);
                item.Click += async (_, _) => await run();
                menu.Items.Add(item);
            }
        }

        private async Task RunTuningProbeAsync(bool undervolt)
        {
            if (PreviewMode) return;
            var what = undervolt
                ? "Checks whether this CPU accepts voltage offsets (Intel OC mailbox, MSR 0x150): reads every voltage plane, writes 0 mV and " +
                  "reads it back, then -10 mV on core and cache for about 2 seconds with a read-back and a VID comparison, then puts the " +
                  "previous offsets back. -10 mV is harmless, and the crash flag covers it anyway. Let the laptop idle while it runs."
                : "Reads the clock offset ranges the NVIDIA driver allows (read-only). Wakes the dGPU briefly; not available in Eco.";
            var answer = _main.WithoutAutoHide(() => MessageBox.Show(this, what + "\n\nRun the probe now?", AppInfo.Name,
                MessageBoxButtons.OKCancel, MessageBoxIcon.Information));
            if (answer != DialogResult.OK) return;

            Enabled = false;
            try
            {
                var progress = new Progress<string>(s => labelFansResult.Text = s);
                var result = undervolt ? await CoreHost.Undervolt.RunLockProbeAsync(progress) : await CoreHost.GpuTuning.RunRangeProbeAsync();
                labelFansResult.Text = $"Probe {result.Name}: {result.Verdict}";
                _main.WithoutAutoHide(() => MessageBox.Show(this, $"Probe {result.Name}: {result.Verdict}\n\n{result.Details}\n\n" +
                    "The result is in the log and the diagnostics report.", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information));
            }
            catch (Exception ex)
            {
                Logger.Error("Tuning probe", ex);
            }
            finally
            {
                Enabled = true;
            }
            await LoadAsync(_editing);
        }

        // ------------------------------------------------------------------------------------------ reset / preview

        /// <summary>Factory Defaults / Reset all also cover GPU clocks and undervolt (G-Helper resets the GPU tab too).</summary>
        private static void ResetTuning(PerformanceMode mode)
        {
            GpuTuning.Reset(mode);
            UndervoltProfiles.Reset(mode);
        }

        private async Task ApplyTuningIfActiveAsync()
        {
            if (CoreHost.PowerModes.Current != _editing) return;
            await CoreHost.GpuTuning.ApplyEditedAsync(_editing);
            await CoreHost.Undervolt.ApplyEditedAsync(_editing);
        }

        private void ApplyTuningPreview()
        {
            _gpuRanges = new GpuTuningRanges("NVIDIA GeForce RTX 5070 Laptop GPU", new ClockRange(-500, 500), new ClockRange(-1000, 1000),
                new ClockRange(-1000, 1000), new ClockRange(-1000, 3000), MaxClockSupported: true);
            _uvStatus = new UndervoltStatus(UndervoltAvailability.Unlocked, "Lock probe: unlocked.");
            ShowTuning(new GpuProfile(PerformanceMode.Turbo, new GpuClocks(100, 300, 0), true),
                new UndervoltProfile(PerformanceMode.Turbo, new UndervoltValues(-50, -50), true, new UndervoltValues(-40, -40)));
            _uvResult = "Written at 12:00:00 (read back OK).";
            ShowUvStatus();
            _gpuResult = "Applied to Turbo at 12:00:00";
            ShowGpuNote();
        }
    }
}
