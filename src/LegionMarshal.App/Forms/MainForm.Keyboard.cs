using LegionMarshal.App.UI;
using LegionMarshal.Core;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Lighting;
using LegionMarshal.Core.Logging;

namespace LegionMarshal.App.Forms
{
    /// <summary>Keyboard section: effect and colour, like G-Helper's Aura row. The rest is in the Extra window.</summary>
    public sealed partial class MainForm
    {
        private sealed record EffectItem(string Text, LightingEffect? Effect)
        {
            public override string ToString() => Text;
        }

        internal static readonly LightingState PreviewLighting =
            new(new LightingSettings(LightingEffect.ColorWave, Color.FromArgb(0x15, 0x8D, 0xDD), 2, LightingDirection.LeftToRight), 7, 5);

        private bool _showingLighting;

        private void InitKeyboardEvents()
        {
            comboKeyboard.DropDownStyle = ComboBoxStyle.DropDownList;
            comboKeyboard.AccessibleName = "Keyboard effect";
            // Committed = picked by the user; filling the list doesn't raise it.
            comboKeyboard.SelectionChangeCommitted += async (_, _) =>
            {
                if (comboKeyboard.SelectedItem is EffectItem { Effect: { } effect })
                    await ChangeLightingAsync(() => CoreHost.Lighting.SetEffectAsync(effect));
            };
            buttonKeyboardColor.Click += async (_, _) => await PickColorAsync();
            labelBacklight.Click += (_, _) => ToggleExtra();
        }

        private async Task PickColorAsync()
        {
            if (PreviewMode || !CoreHost.IsInitialized) return;
            using var dialog = new ColorDialog
            {
                AllowFullOpen = true,
                FullOpen = true,
                Color = CoreHost.Lighting.Last?.Settings.Color ?? Color.White,
            };
            if (WithoutAutoHide(() => dialog.ShowDialog(this)) != DialogResult.OK) return;
            var color = Color.FromArgb(255, dialog.Color.R, dialog.Color.G, dialog.Color.B);
            await ChangeLightingAsync(() => CoreHost.Lighting.SetColorAsync(color));
        }

        /// <summary>Runs one lighting change; both windows follow through LightingService.Changed. Also used by the Extra window.</summary>
        internal async Task ChangeLightingAsync(Func<Task<bool>> change)
        {
            if (PreviewMode || !CoreHost.IsInitialized || _showingLighting) return;
            try
            {
                if (await change()) return;
                ShowLighting();
                WithoutAutoHide(() => MessageBox.Show(this,
                    "Couldn't change the keyboard lighting. If Lenovo Vantage is enabled, turn it off (tray menu, Conflicting software). Details are in the log.",
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
            }
            catch (Exception ex)
            {
                Logger.Error("Keyboard lighting", ex);
            }
        }

        private void ShowLighting()
        {
            if (CoreHost.Lighting.Kind == LightingKind.None) return;
            ShowLighting(CoreHost.Lighting.Kind, CoreHost.Lighting.Last, CoreHost.Lighting.Blanked);
            if (_extra is { IsDisposed: false, Visible: true }) _extra.ShowLighting();
        }

        private void ShowLighting(LightingKind kind, LightingState? state, bool blanked)
        {
            _showingLighting = true;
            try
            {
                var effect = state?.Settings.Effect;
                var items = LightingRules.Effects(kind).Select(e => new EffectItem(LightingRules.Label(e), e)).ToList();
                if (effect is null) items.Insert(0, new EffectItem(state is null ? "Unknown" : state.Empty ? "Off" : "Other", null));
                comboKeyboard.BeginUpdate();
                comboKeyboard.Items.Clear();
                comboKeyboard.Items.AddRange(items.Cast<object>().ToArray());
                comboKeyboard.SelectedIndex = items.FindIndex(i => i.Effect == effect);
                comboKeyboard.EndUpdate();

                var color = state?.Settings.Color;
                var old = buttonKeyboardColor.Image;
                buttonKeyboardColor.Image = color is { } c ? Swatch(c) : null;
                buttonKeyboardColor.ImageAlign = ContentAlignment.MiddleCenter;
                buttonKeyboardColor.TextImageRelation = TextImageRelation.ImageBeforeText;
                old?.Dispose();

                labelBacklight.Text = state is null ? "The keyboard didn't answer (see the log)"
                    : blanked ? "Light off until you plug in (Extra)"
                    : state.Empty ? $"Profile {state.Profile} is off. Pick an effect or press Fn+Space"
                    : state.Brightness == 0 ? "Brightness is 0 (Extra)"
                    : "";
            }
            finally
            {
                _showingLighting = false;
            }
        }

        private Bitmap Swatch(Color color)
        {
            var size = Math.Max(12, 24 * DeviceDpi / 192);
            var bitmap = new Bitmap(size + size / 3, size);
            using var g = Graphics.FromImage(bitmap);
            using var brush = new SolidBrush(color);
            using var pen = new Pen(Color.Gray);
            g.FillRectangle(brush, 0, 0, size - 1, size - 1);
            g.DrawRectangle(pen, 0, 0, size - 1, size - 1);
            return bitmap;
        }
    }
}
