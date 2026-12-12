// Layout ported from G-Helper (https://github.com/seerge/g-helper, app/Fans.Designer.cs), GPL-3.0.
// Kept: power-limit sliders on the left, fan charts on the right, mode combo in the title, Factory Defaults +
// "Apply Custom Fan Curve" / "Apply Power Limits" boxes. ASUS-only parts (XG Mobile, boost, undervolt, NVIDIA,
// hysteresis, calibrate, add/rename modes) removed; Lenovo rows (native mode, probes, safety guard) added.
using System.Windows.Forms.DataVisualization.Charting;
using LegionMarshal.App.Resources;
using LegionMarshal.App.UI;

namespace LegionMarshal.App.Forms
{
    partial class FansForm
    {
        private System.ComponentModel.IContainer components = null!;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            components = new System.ComponentModel.Container();
            toolTip = new ToolTip(components);

            panelSliders = new Panel();
            panelTitleCPU = new Panel();
            pictureCPU = new PictureBox();
            labelPowerLimits = new Label();
            panelLimits = new Panel();
            panelApplyPower = new Panel();
            checkApplyPower = new RCheckBox();
            panelTitleProfile = new Panel();
            pictureProfile = new PictureBox();
            labelProfileTitle = new Label();
            panelProfile = new Panel();
            checkNative = new CheckBox();
            labelNative = new Label();
            panelGuard = new Panel();
            pictureGuard = new PictureBox();
            labelGuard = new Label();
            panelButtons = new TableLayoutPanel();
            buttonProbes = new RButton();
            buttonResetAll = new RButton();

            panelFans = new Panel();
            panelTitleFans = new Panel();
            pictureFans = new PictureBox();
            labelFans = new Label();
            comboModes = new RComboBox();
            labelFansNote = new Label();
            tableFanCharts = new TableLayoutPanel();
            chartCPU = new Chart();
            chartGPU = new Chart();
            labelTip = new Label();
            panelApplyFans = new Panel();
            buttonReset = new RButton();
            checkApplyFans = new RCheckBox();
            labelFansResult = new Label();

            ((System.ComponentModel.ISupportInitialize)chartCPU).BeginInit();
            ((System.ComponentModel.ISupportInitialize)chartGPU).BeginInit();
            SuspendLayout();

            // ============================ Left: power limits ============================
            panelSliders.Controls.Add(panelButtons);
            panelSliders.Controls.Add(panelGuard);
            panelSliders.Controls.Add(panelProfile);
            panelSliders.Controls.Add(panelTitleProfile);
            panelSliders.Controls.Add(panelApplyPower);
            panelSliders.Controls.Add(panelLimits);
            panelSliders.Controls.Add(panelTitleCPU);
            panelSliders.Dock = DockStyle.Left;
            panelSliders.Margin = new Padding(0);
            panelSliders.MinimumSize = new Size(530, 0);
            panelSliders.Name = "panelSliders";
            panelSliders.Padding = new Padding(10, 0, 0, 0);
            panelSliders.Size = new Size(530, 1000);

            TitlePanel(panelTitleCPU, "panelTitleCPU", pictureCPU, AppResources.Cpu, labelPowerLimits, "Power Limits");

            panelLimits.AutoSize = true;
            panelLimits.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelLimits.Dock = DockStyle.Top;
            panelLimits.Name = "panelLimits";

            panelApplyPower.AutoSize = true;
            panelApplyPower.Controls.Add(checkApplyPower);
            panelApplyPower.Dock = DockStyle.Top;
            panelApplyPower.Name = "panelApplyPower";
            panelApplyPower.Padding = new Padding(15, 15, 15, 15);

            ApplyBox(checkApplyPower, "checkApplyPower", "Apply Power Limits");
            checkApplyPower.Dock = DockStyle.Top;

            TitlePanel(panelTitleProfile, "panelTitleProfile", pictureProfile, AppResources.Settings, labelProfileTitle, "Profile");

            panelProfile.AutoSize = true;
            panelProfile.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelProfile.Controls.Add(labelNative);
            panelProfile.Controls.Add(checkNative);
            panelProfile.Dock = DockStyle.Top;
            panelProfile.Name = "panelProfile";
            panelProfile.Padding = new Padding(15, 0, 15, 10);

            checkNative.AutoSize = true;
            checkNative.Dock = DockStyle.Top;
            checkNative.Name = "checkNative";
            checkNative.Padding = new Padding(3);
            checkNative.Text = "Use native mode";
            checkNative.UseVisualStyleBackColor = true;

            labelNative.Dock = DockStyle.Top;
            labelNative.ForeColor = SystemColors.GrayText;
            labelNative.MaximumSize = new Size(500, 0);
            labelNative.AutoSize = true;
            labelNative.Name = "labelNative";
            labelNative.Padding = new Padding(3, 0, 3, 0);

            panelGuard.AutoSize = true;
            panelGuard.Controls.Add(labelGuard);
            panelGuard.Controls.Add(pictureGuard);
            panelGuard.Dock = DockStyle.Top;
            panelGuard.MinimumSize = new Size(0, 50);
            panelGuard.Name = "panelGuard";
            panelGuard.Padding = new Padding(15, 5, 15, 5);

            pictureGuard.BackgroundImage = AppResources.Temperature;
            pictureGuard.BackgroundImageLayout = ImageLayout.Zoom;
            pictureGuard.Location = new Point(18, 9);
            pictureGuard.Size = new Size(32, 32);
            pictureGuard.TabStop = false;

            labelGuard.AutoSize = true;
            labelGuard.Location = new Point(56, 8);
            labelGuard.MaximumSize = new Size(450, 0);
            labelGuard.Name = "labelGuard";

            panelButtons.ColumnCount = 2;
            panelButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            panelButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            panelButtons.Controls.Add(buttonProbes, 0, 0);
            panelButtons.Controls.Add(buttonResetAll, 1, 0);
            panelButtons.Dock = DockStyle.Top;
            panelButtons.Name = "panelButtons";
            panelButtons.Padding = new Padding(10, 5, 10, 5);
            panelButtons.RowCount = 1;
            panelButtons.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            panelButtons.Size = new Size(520, 70);

            SecondaryButton(buttonProbes, "buttonProbes", "Probes...");
            SecondaryButton(buttonResetAll, "buttonResetAll", "Reset all profiles");

            // ============================ Right: fan curves ============================
            panelFans.Controls.Add(labelTip);
            panelFans.Controls.Add(tableFanCharts);
            panelFans.Controls.Add(labelFansNote);
            panelFans.Controls.Add(panelTitleFans);
            panelFans.Controls.Add(panelApplyFans);
            panelFans.Dock = DockStyle.Fill;
            panelFans.Margin = new Padding(0);
            panelFans.MinimumSize = new Size(816, 0);
            panelFans.Name = "panelFans";
            panelFans.Padding = new Padding(0, 0, 10, 0);

            panelTitleFans.Controls.Add(comboModes);
            panelTitleFans.Controls.Add(pictureFans);
            panelTitleFans.Controls.Add(labelFans);
            panelTitleFans.Dock = DockStyle.Top;
            panelTitleFans.Name = "panelTitleFans";
            panelTitleFans.Padding = new Padding(0, 10, 10, 10);
            panelTitleFans.Size = new Size(810, 66);

            pictureFans.BackgroundImage = AppResources.Fan;
            pictureFans.BackgroundImageLayout = ImageLayout.Zoom;
            pictureFans.Location = new Point(18, 18);
            pictureFans.Size = new Size(32, 32);
            pictureFans.TabStop = false;

            labelFans.AutoSize = true;
            labelFans.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            labelFans.Location = new Point(53, 17);
            labelFans.Name = "labelFans";
            labelFans.Text = "Fan Curve";

            comboModes.BorderColor = Color.White;
            comboModes.ButtonColor = Color.FromArgb(255, 255, 255);
            comboModes.Dock = DockStyle.Right;
            comboModes.DropDownStyle = ComboBoxStyle.DropDownList;
            comboModes.FlatStyle = FlatStyle.Flat;
            comboModes.Margin = new Padding(0, 3, 6, 4);
            comboModes.Name = "comboModes";
            comboModes.Size = new Size(290, 40);

            labelFansNote.Dock = DockStyle.Top;
            labelFansNote.ForeColor = SystemColors.GrayText;
            labelFansNote.Name = "labelFansNote";
            labelFansNote.Padding = new Padding(18, 0, 10, 0);
            labelFansNote.Size = new Size(810, 100);
            labelFansNote.Text = "Both fans share one table. A fan runs at the highest step any of its sensors reached; the CPU fan also follows the chipset (PCH, lower labels). Shift+drag moves all points.";

            tableFanCharts.ColumnCount = 1;
            tableFanCharts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            tableFanCharts.Controls.Add(chartCPU, 0, 0);
            tableFanCharts.Controls.Add(chartGPU, 0, 1);
            tableFanCharts.Dock = DockStyle.Fill;
            tableFanCharts.Name = "tableFanCharts";
            tableFanCharts.Padding = new Padding(10, 0, 10, 5);
            tableFanCharts.RowCount = 2;
            tableFanCharts.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            tableFanCharts.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));

            FanChart(chartCPU, "chartCPU");
            FanChart(chartGPU, "chartGPU");

            labelTip.AutoSize = true;
            labelTip.BackColor = SystemColors.ControlLightLight;
            labelTip.Name = "labelTip";
            labelTip.Padding = new Padding(4);
            labelTip.Visible = false;

            panelApplyFans.Controls.Add(labelFansResult);
            panelApplyFans.Controls.Add(checkApplyFans);
            panelApplyFans.Controls.Add(buttonReset);
            panelApplyFans.Dock = DockStyle.Bottom;
            panelApplyFans.Name = "panelApplyFans";
            panelApplyFans.Size = new Size(810, 116);

            SecondaryButton(buttonReset, "buttonReset", "Factory Defaults");
            buttonReset.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            buttonReset.Dock = DockStyle.None;
            buttonReset.Location = new Point(15, 36);
            buttonReset.Size = new Size(252, 54);

            ApplyBox(checkApplyFans, "checkApplyFans", "Apply Custom Fan Curve");
            checkApplyFans.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            checkApplyFans.AutoSize = true;
            checkApplyFans.Location = new Point(454, 42);

            labelFansResult.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            labelFansResult.ForeColor = SystemColors.GrayText;
            labelFansResult.Location = new Point(15, 0);
            labelFansResult.Name = "labelFansResult";
            labelFansResult.Size = new Size(780, 34);

            // ============================ Form ============================
            AutoScaleDimensions = new SizeF(192F, 192F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(1350, 1100);
            Controls.Add(panelFans);
            Controls.Add(panelSliders);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            Margin = new Padding(4, 2, 4, 2);
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "FansForm";
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Fans and Power";

            ((System.ComponentModel.ISupportInitialize)chartCPU).EndInit();
            ((System.ComponentModel.ISupportInitialize)chartGPU).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        private static void TitlePanel(Panel panel, string name, PictureBox picture, Image image, Label title, string text)
        {
            panel.Controls.Add(picture);
            panel.Controls.Add(title);
            panel.Dock = DockStyle.Top;
            panel.Name = name;
            panel.Size = new Size(520, 60);

            picture.BackgroundImage = image;
            picture.BackgroundImageLayout = ImageLayout.Zoom;
            picture.Location = new Point(10, 18);
            picture.Size = new Size(32, 32);
            picture.TabStop = false;

            title.AutoSize = true;
            title.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            title.Location = new Point(46, 16);
            title.Text = text;
        }

        /// <summary>G-Helper's grey "Apply ..." checkbox.</summary>
        private static void ApplyBox(RCheckBox check, string name, string text)
        {
            check.BackColor = SystemColors.ControlLight;
            check.Margin = new Padding(0);
            check.Name = name;
            check.Padding = new Padding(16, 6, 16, 6);
            check.Size = new Size(341, 48);
            check.Text = text;
            check.UseVisualStyleBackColor = false;
        }

        private static void SecondaryButton(RButton b, string name, string text)
        {
            b.Activated = false;
            b.BackColor = SystemColors.ControlLight;
            b.BorderColor = Color.Transparent;
            b.BorderRadius = 2;
            b.Dock = DockStyle.Fill;
            b.FlatStyle = FlatStyle.Flat;
            b.Margin = new Padding(4, 2, 4, 2);
            b.Name = name;
            b.Secondary = true;
            b.Size = new Size(240, 54);
            b.Text = text;
            b.UseVisualStyleBackColor = false;
        }

        private static void FanChart(Chart chart, string name)
        {
            chart.ChartAreas.Add(new ChartArea("ChartArea1"));
            chart.Titles.Add(new Title { Name = "Title1" });
            chart.Series.Add(new Series("curve"));
            chart.Dock = DockStyle.Fill;
            chart.Margin = new Padding(2, 10, 2, 10);
            chart.Name = name;
        }

        private ToolTip toolTip;

        private Panel panelSliders;
        private Panel panelTitleCPU;
        private PictureBox pictureCPU;
        private Label labelPowerLimits;
        private Panel panelLimits;
        private Panel panelApplyPower;
        private RCheckBox checkApplyPower;
        private Panel panelTitleProfile;
        private PictureBox pictureProfile;
        private Label labelProfileTitle;
        private Panel panelProfile;
        private CheckBox checkNative;
        private Label labelNative;
        private Panel panelGuard;
        private PictureBox pictureGuard;
        private Label labelGuard;
        private TableLayoutPanel panelButtons;
        private RButton buttonProbes;
        private RButton buttonResetAll;

        private Panel panelFans;
        private Panel panelTitleFans;
        private PictureBox pictureFans;
        private Label labelFans;
        private RComboBox comboModes;
        private Label labelFansNote;
        private TableLayoutPanel tableFanCharts;
        private Chart chartCPU;
        private Chart chartGPU;
        private Label labelTip;
        private Panel panelApplyFans;
        private RButton buttonReset;
        private RCheckBox checkApplyFans;
        private Label labelFansResult;
    }
}
