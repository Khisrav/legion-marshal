using LegionMarshal.App.Forms;
using LegionMarshal.App.Resources;
using LegionMarshal.App.UI;
using LegionMarshal.Core;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Config;
using LegionMarshal.Core.Hardware;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;
using Microsoft.Win32;

namespace LegionMarshal.App;

/// <summary>Tray icon + main window lifetime, like G-Helper: lives in the tray, left click toggles the window.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly MainForm _form;
    private readonly NotifyIcon _tray;
    private readonly CustomContextMenu _menu = new();
    private readonly bool _autostart;
    private readonly GlobalHotkey _hotkey;
    private bool _diagnosticsRunning;

    public TrayContext(MainForm form, bool autostart)
    {
        _form = form;
        _autostart = autostart;

        _tray = new NotifyIcon
        {
            Text = AppInfo.Name,
            Icon = AppResources.AppIcon(SystemInformation.SmallIconSize.Width),
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) _form.ToggleFromTray(); };

        // G-Helper: re-assert the icon once, Explorer sometimes drops icons registered very early at logon.
        var trayRetry = new System.Windows.Forms.Timer { Interval = 5000 };
        trayRetry.Tick += (_, _) => { trayRetry.Dispose(); _tray.Visible = false; _tray.Visible = true; };
        trayRetry.Start();

        BuildMenu();

        _form.AboutRequested += (_, _) => ShowAbout();
        _form.DiagnosticsRequested += async (_, _) => await RunDiagnosticsAsync();
        _form.QuitRequested += (_, _) => Quit();
        _form.StartupToggled += async (_, on) => await ToggleStartupAsync(on);
        _form.StateChanged += (_, _) => BuildMenu();
        _form.TrayTextChanged += (_, text) => _tray.Text = Truncate(text, 127);
        _menu.Closed += (_, _) => BuildMenu();

        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        _hotkey = new GlobalHotkey(_form.ToggleFromKey);
        _form.Hotkey = _hotkey;
        CoreHost.OpenKey.Pressed += (_, _) =>
        {
            if (!_form.IsDisposed) _form.BeginInvoke(_form.ToggleFromKey);
        };

        _ = InitializeAsync();
    }

    /// <summary>
    /// G-Helper's SetContextMenu: performance modes and GPU modes on top (current one ticked), then the app items.
    /// Rebuilt whenever the window reports a state change; skipped while the menu is open.
    /// </summary>
    private void BuildMenu()
    {
        if (_menu.Visible) return;

        var padding = new Padding(5);
        foreach (var item in _menu.Items.OfType<ToolStripMenuItem>().ToList()) item.Dispose();
        _menu.Items.Clear();
        _menu.ShowCheckMargin = true;
        _menu.ShowImageMargin = false;

        if (_form.AvailableModes.Count > 0 && _form.Capabilities.Has(Capability.PowerMode))
        {
            Title("Performance Mode");
            foreach (var mode in _form.AvailableModes)
            {
                var item = Add(ModeMapping.DisplayName(mode), () => _ = _form.RequestModeAsync(mode));
                item.Checked = _form.CurrentMode == mode;
            }
            _menu.Items.Add("-");
        }

        if (_form.AvailableGpuModes.Count >= 2 && _form.Capabilities.Has(Capability.GpuMode))
        {
            Title("GPU Mode");
            foreach (var mode in _form.AvailableGpuModes)
            {
                var item = Add(ModeMapping.DisplayName(mode), () => _ = _form.RequestGpuAsync(mode));
                item.Checked = _form.CurrentGpu == mode;
            }
            _menu.Items.Add("-");
        }

        Add($"Open {AppInfo.Name}", () => _form.ShowDocked());
        _menu.Items.Add("-");
        Add("Conflicting software...", ShowConflicts);
        Add("Diagnostics", () => _ = RunDiagnosticsAsync());
        Add("Open log", () => AboutForm.Open(Paths.LogFile));
        Add("About", ShowAbout);
        _menu.Items.Add("-");
        Add("Quit", Quit);

        _menu.Renderer = new CustomMenuRenderer();
        ApplyMenuTheme();
        _tray.ContextMenuStrip = _menu;

        ToolStripMenuItem Add(string text, Action onClick)
        {
            var item = new ToolStripMenuItem(text) { Margin = padding };
            item.Click += (_, _) => onClick();
            _menu.Items.Add(item);
            return item;
        }

        void Title(string text) => _menu.Items.Add(new ToolStripMenuItem(text) { Margin = padding, Enabled = false });
    }

    private void ApplyMenuTheme()
    {
        _menu.BackColor = _form.BackColor;
        _menu.ForeColor = _form.ForeColor;
    }

    private async Task InitializeAsync()
    {
        try
        {
            var snap = await CoreHost.Capabilities.RefreshAsync();
            _form.ApplyCapabilities(snap);
            _tray.Text = Truncate($"{AppInfo.Name} - {snap.Device.DisplayName}", 127);

            // Reads the current modes only. The automations and the mode's fan curve / limits are written only if the
            // user turned them on earlier (rules and Apply boxes are off by default), so a first launch changes nothing.
            await _form.InitializeStateAsync();
            CoreHost.Undervolt.LockDetected += (_, _) => _form.OnUi(() => _tray.ShowBalloonTip(10000, AppInfo.Name,
                "Undervolt not active: the BIOS locks it. See Fans + Power, Advanced.", ToolTipIcon.Warning));
            await CoreHost.Automations.StartAsync();
            await CoreHost.Lighting.StartAsync(); // writes only for "off on battery", or to give back a brightness it took

            // Phase 3: crash-flag check first (resets a crashed undervolt to stock), then the current mode's undervolt and
            // GPU clocks, only if the user ticked their Apply box earlier.
            var undervoltMessage = await CoreHost.Undervolt.StartupAsync();
            await CoreHost.GpuTuning.StartupAsync();
            BuildMenu();

            var startup = CoreHost.Startup;
            startup.StartupCheck();
            _form.SetStartupChecked(startup.IsScheduled());

            if (!_autostart) _form.ShowDocked();

            if (undervoltMessage is not null)
            {
                _tray.ShowBalloonTip(10000, AppInfo.Name, "Undervolt reset to stock after a crash", ToolTipIcon.Warning);
                _form.WithoutAutoHide(() => MessageBox.Show(undervoltMessage, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
            }

            if (!snap.IsLenovoGamingDevice)
            {
                _form.WithoutAutoHide(() => MessageBox.Show(
                    "This doesn't look like a Lenovo Legion / LOQ / IdeaPad Gaming laptop (no Lenovo GameZone WMI interface). " +
                    "Most features will be hidden.\n\nUse Diagnostics to create a report.",
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
            }

            await CheckConflictsAsync();
        }
        catch (Exception ex)
        {
            Logger.Error("Startup", ex);
        }
    }

    private async Task CheckConflictsAsync()
    {
        if (AppConfig.Is("conflicts_dont_ask")) return;

        var running = (await CoreHost.Conflicts.GetStatusAsync()).Where(c => c.State == ConflictState.Running).ToList();
        if (running.Count == 0) return;

        var names = string.Join(", ", running.Select(c => c.Name));
        var answer = _form.WithoutAutoHide(() => MessageBox.Show(
            $"{names} {(running.Count == 1 ? "is" : "are")} running. These programs control the same hardware as {AppInfo.Name} " +
            "and can override its settings.\n\nOpen the list to disable them?\n\n(Cancel = don't ask again)",
            AppInfo.Name, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information));

        if (answer == DialogResult.Yes) ShowConflicts();
        else if (answer == DialogResult.Cancel) AppConfig.Set("conflicts_dont_ask", true);
    }

    private void ShowConflicts()
    {
        using var form = new ConflictsForm();
        _form.WithoutAutoHide(() => form.ShowDialog());
    }

    private void ShowAbout()
    {
        using var form = new AboutForm();
        _form.WithoutAutoHide(() => form.ShowDialog());
    }

    private async Task ToggleStartupAsync(bool on)
    {
        var startup = CoreHost.Startup;
        var ok = await Task.Run(() => on ? startup.Schedule() : startup.Unschedule());
        if (!ok)
        {
            _form.WithoutAutoHide(() => MessageBox.Show("Couldn't change the autostart task. See the log for details.",
                AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning));
        }
        _form.SetStartupChecked(startup.IsScheduled());
    }

    private async Task RunDiagnosticsAsync()
    {
        if (_diagnosticsRunning) return;
        _diagnosticsRunning = true;
        try
        {
            _tray.ShowBalloonTip(3000, AppInfo.Name, "Collecting diagnostics...", ToolTipIcon.Info);
            var path = await CoreHost.Diagnostics.WriteReportAsync();
            AboutForm.Open(path);
        }
        catch (Exception ex)
        {
            Logger.Error("Diagnostics", ex);
            _form.WithoutAutoHide(() => MessageBox.Show("Diagnostics failed: " + ex.Message, AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning));
        }
        finally
        {
            _diagnosticsRunning = false;
        }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is not (UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.VisualStyle)) return;
        if (_form.IsDisposed) return;
        _form.BeginInvoke(() =>
        {
            if (!_form.InitTheme()) return;
            foreach (var owned in _form.OwnedForms.OfType<RForm>()) owned.InitTheme();
            _form.ReapplyAccents();
            ApplyMenuTheme();
            Logger.WriteLine($"Theme changed: dark={_form.darkTheme}");
        });
    }

    private void Quit()
    {
        Logger.WriteLine("Quit requested");
        if (CoreHost.IsInitialized)
        {
            CoreHost.Undervolt.Shutdown();
            CoreHost.Lighting.Shutdown();
        }
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _hotkey.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _form.Dispose();
        ExitThread();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];
}
