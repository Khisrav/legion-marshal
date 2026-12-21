using LegionMarshal.App.UI;
using LegionMarshal.Core.Automation;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;

namespace LegionMarshal.App.Forms
{
    /// <summary>Automations section of the Extra window: one rule per power source for mode, games, GPU mode and refresh rate.</summary>
    public sealed partial class ExtraForm
    {
        /// <summary>One combobox entry. <see cref="ToString"/> is what the combobox shows.</summary>
        private sealed record Choice<T>(string Text, T Value)
        {
            public override string ToString() => Text;
        }

        private const string DontChange = "Don't change";

        private void InitAutomationEvents()
        {
            OnPick<ModeRule>(comboModeAc, v => CoreHost.Automations.SetModeRuleAsync(true, v));
            OnPick<ModeRule>(comboModeBattery, v => CoreHost.Automations.SetModeRuleAsync(false, v));
            OnPick<PerformanceMode?>(comboGameAc, v => CoreHost.Automations.SetGameRuleAsync(true, v));
            OnPick<PerformanceMode?>(comboGameBattery, v => CoreHost.Automations.SetGameRuleAsync(false, v));
            OnPick<GpuMode?>(comboGpuAc, v => CoreHost.Automations.SetGpuRuleAsync(true, v));
            OnPick<GpuMode?>(comboGpuBattery, v => CoreHost.Automations.SetGpuRuleAsync(false, v));
            OnPick<string>(comboScreenAc, v => CoreHost.Automations.SetRefreshRuleAsync(true, v));
            OnPick<string>(comboScreenBattery, v => CoreHost.Automations.SetRefreshRuleAsync(false, v));
            checkFnQ.CheckedChanged += (_, _) =>
            {
                if (_loading || PreviewMode) return;
                AutomationSettings.SetFnQApply(checkFnQ.Checked);
                Logger.WriteLine($"Fn+Q applies custom fans / limits: {checkFnQ.Checked}");
            };

            Tip("Applied when you plug in or unplug, and when the app starts. \"Last used\" remembers the mode you pick on each power source.",
                labelAutoMode, comboModeAc, comboModeBattery);
            Tip("Switches when a game starts and back when it ends (games known to Windows, or Windows Game Mode). Picking another mode while playing wins until the game ends.",
                labelAutoGame, comboGameAc, comboGameBattery);
            Tip("Applied when you plug in or unplug, and when the app starts. Ultimate isn't offered because it needs a restart, and it is never left automatically.",
                labelAutoGpu, comboGpuAc, comboGpuBattery);
            Tip("The rates behind the screen's Auto button. Choosing a rate turns Auto on; clicking a rate in the main window turns it off.",
                labelAutoScreen, comboScreenAc, comboScreenBattery);
            Tip("A mode with a custom curve or limits runs as firmware Custom, so the power LED shows Custom about a second after Fn+Q. " +
                "Fn+Q then steps Silent, Balanced, Turbo, Silent. Off: Fn+Q gives the plain Lenovo modes.", checkFnQ);

            void Tip(string text, params Control[] controls)
            {
                foreach (var c in controls) toolTip.SetToolTip(c, text);
            }
        }

        private void OnPick<T>(RComboBox combo, Func<T, Task> set)
        {
            combo.SelectedIndexChanged += async (_, _) =>
            {
                if (_loading || PreviewMode || combo.SelectedItem is not Choice<T> choice) return;
                try
                {
                    await set(choice.Value);
                    // Picking a rate can turn screen Auto on or off, which changes what the other box shows.
                    if (combo == comboScreenAc || combo == comboScreenBattery) await ReloadAutomationsAsync();
                }
                catch (Exception ex)
                {
                    Logger.Error("Automations", ex);
                }
            };
        }

        private async Task ReloadAutomationsAsync()
        {
            var rates = (await CoreHost.Screen.GetAsync(withOverdrive: false)).AvailableHz;
            if (IsDisposed || _loading) return;
            _loading = true;
            try { ShowAutomations(rates, _main.AvailableModes, _main.AvailableGpuModes, CoreHost.Screen.Auto); }
            finally { _loading = false; }
        }

        /// <summary>Fills the boxes with what this machine offers and selects the stored rules. The caller sets _loading.</summary>
        private void ShowAutomations(IReadOnlyList<int> rates, IReadOnlyList<PerformanceMode> modes, IReadOnlyList<GpuMode> gpus, bool screenAuto)
        {
            foreach (var (onAc, mode, game, gpu, screen) in new[]
                     {
                         (true, comboModeAc, comboGameAc, comboGpuAc, comboScreenAc),
                         (false, comboModeBattery, comboGameBattery, comboGpuBattery, comboScreenBattery),
                     })
            {
                Fill(mode, AutomationSettings.Mode(onAc),
                [
                    new(DontChange, ModeRule.None),
                    new("Last used", ModeRule.Last),
                    .. modes.Select(m => new Choice<ModeRule>(ModeMapping.DisplayName(m), new ModeRule(false, m))),
                ]);
                Fill(game, AutomationSettings.Game(onAc),
                    [new(DontChange, null), .. modes.Select(m => new Choice<PerformanceMode?>(ModeMapping.DisplayName(m), m))]);
                Fill(gpu, AutomationSettings.Gpu(onAc),
                    [new(DontChange, null), .. gpus.Where(GpuRule.Allowed.Contains).Select(g => new Choice<GpuMode?>(ModeMapping.DisplayName(g), g))]);

                var low = AutoSwitchPolicy.LowRefresh(rates);
                var rule = screenAuto ? AutomationSettings.Refresh(onAc) : RefreshRule.None;
                Fill(screen, rule == RefreshRule.Low ? low.ToString() : rule,
                [
                    new(DontChange, RefreshRule.None),
                    .. rates.Select(hz => new Choice<string>($"{hz}Hz", hz.ToString())),
                    new("Highest", RefreshRule.Max),
                ]);
            }
            checkFnQ.Checked = AutomationSettings.FnQApply;
        }

        private static void Fill<T>(RComboBox combo, T selected, List<Choice<T>> choices)
        {
            combo.BeginUpdate();
            combo.Items.Clear();
            combo.Items.AddRange(choices.Cast<object>().ToArray());
            combo.SelectedIndex = Math.Max(0, choices.FindIndex(c => EqualityComparer<T>.Default.Equals(c.Value, selected)));
            combo.EndUpdate();
        }
    }
}
