using System.Diagnostics;
using LegionMarshal.App.UI;
using LegionMarshal.Core;

namespace LegionMarshal.App.Forms;

public sealed class AboutForm : RForm
{
    private static readonly (string Text, string Url)[] Credits =
    [
        ("Legion Marshal: source code, downloads and issues", AppInfo.RepositoryUrl),
        ("G-Helper by seerge (UI, controls and behaviour this app is modelled on)", "https://github.com/seerge/g-helper"),
        ("Lenovo Legion Toolkit by Bartosz Cichecki (hardware library)", "https://github.com/BartoszCichecki/LenovoLegionToolkit"),
        ("Lenovo Legion Toolkit fork by XKaguya (maintained library used here)", "https://github.com/XKaguya/LenovoLegionToolkit"),
        ("Section icons by Icons8, via G-Helper", "https://icons8.com"),
    ];

    public AboutForm()
    {
        Text = $"About {AppInfo.Name}";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterScreen;
        Padding = new Padding(16);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var layout = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            WrapContents = false,
            MaximumSize = new Size(460, 0),
        };

        layout.Controls.Add(new Label { Text = $"{AppInfo.Name} {AppInfo.VersionString}", Font = new Font("Segoe UI", 12F, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 0, 0, 8) });
        layout.Controls.Add(Wrapped("A lightweight control app for Lenovo Legion, LOQ and IdeaPad Gaming laptops. Free software under the GNU GPL v3."));
        layout.Controls.Add(Wrapped(AppInfo.Disclaimer, SystemColors.GrayText));
        layout.Controls.Add(new Label { Text = "Links and credits", Font = new Font("Segoe UI", 9F, FontStyle.Bold), AutoSize = true, Margin = new Padding(0, 12, 0, 4) });

        foreach (var (text, url) in Credits)
        {
            var link = new LinkLabel { Text = text, AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(0, 2, 0, 2) };
            link.LinkClicked += (_, _) => Open(url);
            layout.Controls.Add(link);
        }

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 16, 0, 0), WrapContents = false };
        buttons.Controls.Add(Button("Open log", () => Open(Paths.LogFile)));
        buttons.Controls.Add(Button("Open data folder", () => Open(Paths.AppDataDir)));
        buttons.Controls.Add(Button("Close", Close));
        layout.Controls.Add(buttons);

        Controls.Add(layout);
        InitTheme();
    }

    private static Label Wrapped(string text, Color? color = null) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(440, 0),
        Margin = new Padding(0, 0, 0, 6),
        ForeColor = color ?? SystemColors.ControlText,
    };

    private static RButton Button(string text, Action onClick)
    {
        var b = new RButton
        {
            Text = text,
            Secondary = true,
            BorderRadius = 2,
            AutoSize = true,
            MinimumSize = new Size(120, 34),
            Margin = new Padding(0, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    internal static void Open(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
