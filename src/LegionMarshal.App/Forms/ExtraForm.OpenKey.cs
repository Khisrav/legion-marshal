using System.Runtime.InteropServices;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Services;

namespace LegionMarshal.App.Forms
{
    /// <summary>
    /// "Shortcut to open the app": click, then press a key combination. An Fn key works too if the firmware reports it
    /// (Windows never sees Fn itself); it is then used in addition to the shortcut.
    /// </summary>
    public sealed partial class ExtraForm
    {
        private bool _learningKey;

        private void InitOpenKey()
        {
            buttonOpenKey.Click += async (_, _) => await LearnOpenKeyAsync();
            Deactivate += (_, _) => StopLearning();
            VisibleChanged += (_, _) =>
            {
                if (!Visible) StopLearning();
            };
            toolTip.SetToolTip(buttonOpenKey,
                "Click, then press the new shortcut: a key with Ctrl, Alt or Win, or an Fn key the laptop reports.\n" +
                "Esc cancels. Backspace goes back to " + Hotkey.Default + ".");
        }

        private void ShowOpenKey()
        {
            if (_main.Hotkey is not { } hotkey) return;
            buttonOpenKey.Text = CoreHost.OpenKey.Code is { } code ? $"{OpenKeyService.Describe(code)} / {hotkey.Current}" : hotkey.Current.ToString();
        }

        private async Task LearnOpenKeyAsync()
        {
            if (PreviewMode || !CoreHost.IsInitialized || _main.Hotkey is not { } hotkey) return;
            if (_learningKey)
            {
                StopLearning();
                return;
            }

            _learningKey = true;
            hotkey.Suspend();
            buttonOpenKey.Text = "Press the shortcut...";
            await CoreHost.OpenKey.LearnAsync(TimeSpan.FromSeconds(15)); // ends early when a shortcut is typed or cancelled
            _learningKey = false;
            hotkey.Resume();
            if (!IsDisposed && !_keyMessage) ShowOpenKey();
            _keyMessage = false;
        }

        /// <summary>The button shows why the last try failed; don't overwrite that when learning ends.</summary>
        private bool _keyMessage;

        private void StopLearning()
        {
            if (_learningKey) CoreHost.OpenKey.CancelLearning();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_learningKey) return base.ProcessCmdKey(ref msg, keyData);

            var key = keyData & Keys.KeyCode;
            if (Hotkey.IsModifier(key)) return true; // wait for the key itself

            var pressed = new Hotkey(keyData.HasFlag(Keys.Control), keyData.HasFlag(Keys.Alt), keyData.HasFlag(Keys.Shift),
                GetKeyState((int)Keys.LWin) < 0 || GetKeyState((int)Keys.RWin) < 0, key);
            var plain = pressed is { Ctrl: false, Alt: false, Shift: false, Win: false };

            if (plain && key == Keys.Escape)
            {
                StopLearning();
                return true;
            }
            if (plain && key == Keys.Back)
            {
                CoreHost.OpenKey.Clear();
                pressed = Hotkey.Default;
            }
            else if (!pressed.IsValid)
            {
                buttonOpenKey.Text = "Add Ctrl, Alt or Win";
                return true; // keep listening
            }

            if (_main.Hotkey?.TryChange(pressed) != true)
            {
                buttonOpenKey.Text = $"{pressed} is taken";
                _keyMessage = true;
            }
            StopLearning();
            return true;
        }

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int key);
    }
}
