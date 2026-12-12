using LegionMarshal.App.UI;
using LegionMarshal.Core;
using LegionMarshal.Core.Boot;
using LegionMarshal.Core.Logging;
using LegionMarshal.Core.Services;

namespace LegionMarshal.App.Forms;

/// <summary>Lists Lenovo software that fights over the same WMI interface and lets the user disable or re-enable it.</summary>
public sealed class ConflictsForm : RForm
{
    private readonly TableLayoutPanel _table;
    private readonly Label _status;

    public ConflictsForm()
    {
        Text = "Conflicting software";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(16);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        layout.Controls.Add(new Label
        {
            Text = "These programs control the same hardware as Legion Marshal and can undo its settings. " +
                   "Disabling stops their services, scheduled tasks and processes. You can re-enable them here at any time.",
            AutoSize = true,
            MaximumSize = new Size(480, 0),
            Margin = new Padding(0, 0, 0, 12),
        });

        _table = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Margin = new Padding(0) };
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        _table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        layout.Controls.Add(_table);

        _status = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(0, 12, 0, 0), Text = "Checking..." };
        layout.Controls.Add(_status);

        Controls.Add(layout);
        InitTheme();

        Shown += async (_, _) => await RefreshListAsync();
    }

    private async Task RefreshListAsync()
    {
        _status.Text = "Checking...";
        var list = await CoreHost.Conflicts.GetStatusAsync();

        _table.SuspendLayout();
        _table.Controls.Clear();
        _table.RowCount = 0;
        foreach (var c in list)
        {
            _table.RowCount++;
            _table.Controls.Add(new Label { Text = c.Name, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 8, 0, 8) });
            _table.Controls.Add(new Label
            {
                Text = c.State switch { ConflictState.Running => "Running", ConflictState.Disabled => "Disabled", _ => "Not installed" },
                ForeColor = c.State == ConflictState.Running ? colorTurbo : SystemColors.GrayText,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
            });
            _table.Controls.Add(ActionFor(c) ?? new Label());
        }
        _table.ResumeLayout(true);
        _status.Text = list.Any(c => c.State == ConflictState.Running) ? "Conflicts found." : "No conflicts running.";
    }

    private Control? ActionFor(ConflictStatus c)
    {
        if (c.App == ConflictingApp.LegionToolkit)
            return c.State == ConflictState.Running
                ? new Label { Text = "Quit it from its tray icon", AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Left }
                : null;

        if (c.State == ConflictState.NotInstalled) return null;

        var disable = c.State == ConflictState.Running;
        var button = new RButton
        {
            Text = disable ? "Disable" : "Re-enable",
            Secondary = !disable,
            BorderRadius = 2,
            Size = new Size(120, 32),
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 2, 0, 2),
        };
        button.Click += async (_, _) =>
        {
            button.Enabled = false;
            _status.Text = disable ? $"Disabling {c.Name}..." : $"Re-enabling {c.Name}...";
            try
            {
                if (disable) await CoreHost.Conflicts.DisableAsync(c.App);
                else await CoreHost.Conflicts.EnableAsync(c.App);
            }
            catch (Exception ex)
            {
                Logger.Error($"Changing {c.Name}", ex);
                MessageBox.Show(this, ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            await RefreshListAsync();
        };
        return button;
    }
}
