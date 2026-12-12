// Layout ported from G-Helper (https://github.com/seerge/g-helper, app/Fans.Designer.cs), GPL-3.0.
// Kept: power-limit sliders on the left, fan charts on the right, mode combo in the title, Factory Defaults +
// "Apply Custom Fan Curve" / "Apply Power Limits" boxes. ASUS-only parts (XG Mobile, boost, AMD UV,
// hysteresis, calibrate, add/rename modes) removed; Lenovo rows (native mode, probes, safety guard) added. Phase 3: the
// CPU / GPU / Advanced navigation with panelGPU (NVIDIA clocks) and panelAdvanced (Intel undervolt).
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
            panelNav = new TableLayoutPanel();
            buttonNavCPU = new RButton();
            buttonNavGPU = new RButton();
            buttonNavAdvanced = new RButton();
            panelPower = new Panel();
            panelGPU = new Panel();
            panelTitleGPU = new Panel();
            pictureGPU = new PictureBox();
            labelGPUTitle = new Label();
            panelGpuRows = new Panel();
            panelApplyGpu = new Panel();
            checkApplyGpu = new RCheckBox();
            labelGpuNote = new Label();
            panelAdvanced = new Panel();
            panelTitleUV = new Panel();
            pictureUV = new PictureBox();
            labelUVTitle = new Label();
            labelRisky = new Label();
            panelUvRows = new Panel();
            panelApplyUV = new Panel();
            checkApplyUV = new RCheckBox();
            labelUVStatus = new Label();
            panelUVButtons = new TableLayoutPanel();
            buttonUVReset = new RButton();
            buttonUVProbe = new RButton();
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

            // ============================ Left: CPU / GPU / Advanced (G-Helper navigation) ============================
            // Dock = Top stacks the last added on top.
            panelSliders.Controls.Add(panelButtons);
            panelSliders.Controls.Add(panelAdvanced);
            panelSliders.Controls.Add(panelGPU);
            panelSliders.Controls.Add(panelPower);
            panelSliders.Controls.Add(panelNav);
            panelSliders.Dock = DockStyle.Left;
            panelSliders.Margin = new Padding(0);
            panelSliders.MinimumSize = new Size(530, 0);
            panelSliders.Name = "panelSliders";
            panelSliders.Padding = new Padding(10, 0, 0, 0);
            panelSliders.Size = new Size(530, 1000);

            panelNav.ColumnCount = 3;
            panelNav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333F));
            panelNav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333F));
            panelNav.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333F));
            panelNav.Controls.Add(buttonNavCPU, 0, 0);
            panelNav.Controls.Add(buttonNavGPU, 1, 0);
            panelNav.Controls.Add(buttonNavAdvanced, 2, 0);
            panelNav.Dock = DockStyle.Top;
            panelNav.Name = "panelNav";
            panelNav.Padding = new Padding(0, 8, 0, 1);
            panelNav.RowCount = 1;
            panelNav.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            panelNav.Size = new Size(520, 70);

            SecondaryButton(buttonNavCPU, "buttonNavCPU", "CPU");
            SecondaryButton(buttonNavGPU, "buttonNavGPU", "GPU");
            SecondaryButton(buttonNavAdvanced, "buttonNavAdvanced", "Advanced");

            // ---- CPU: the Phase 2 power-limit column
            panelPower.AutoSize = true;
            panelPower.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelPower.Controls.Add(panelGuard);
            panelPower.Controls.Add(panelProfile);
            panelPower.Controls.Add(panelTitleProfile);
            panelPower.Controls.Add(panelApplyPower);
            panelPower.Controls.Add(panelLimits);
            panelPower.Controls.Add(panelTitleCPU);
            panelPower.Dock = DockStyle.Top;
            panelPower.Name = "panelPower";

            // ---- GPU: NVIDIA clock offsets and clock limit (G-Helper panelGPU)
            panelGPU.AutoSize = true;
            panelGPU.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelGPU.Controls.Add(labelGpuNote);
            panelGPU.Controls.Add(panelApplyGpu);
            panelGPU.Controls.Add(panelGpuRows);
            panelGPU.Controls.Add(panelTitleGPU);
            panelGPU.Dock = DockStyle.Top;
            panelGPU.Name = "panelGPU";
            panelGPU.Visible = false;

            TitlePanel(panelTitleGPU, "panelTitleGPU", pictureGPU, AppResources.Gpu, labelGPUTitle, "GPU Settings");

            panelGpuRows.AutoSize = true;
            panelGpuRows.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelGpuRows.Dock = DockStyle.Top;
            panelGpuRows.Name = "panelGpuRows";

            panelApplyGpu.AutoSize = true;
            panelApplyGpu.Controls.Add(checkApplyGpu);
            panelApplyGpu.Dock = DockStyle.Top;
            panelApplyGpu.Name = "panelApplyGpu";
            panelApplyGpu.Padding = new Padding(15, 15, 15, 5);
            ApplyBox(checkApplyGpu, "checkApplyGpu", "Apply GPU Clocks");
            checkApplyGpu.Dock = DockStyle.Top;

            Note(labelGpuNote, "labelGpuNote");

            // ---- Advanced: Intel undervolt (G-Helper panelAdvanced)
            panelAdvanced.AutoSize = true;
            panelAdvanced.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelAdvanced.Controls.Add(panelUVButtons);
            panelAdvanced.Controls.Add(labelUVStatus);
            panelAdvanced.Controls.Add(panelApplyUV);
            panelAdvanced.Controls.Add(panelUvRows);
            panelAdvanced.Controls.Add(labelRisky);
            panelAdvanced.Controls.Add(panelTitleUV);
            panelAdvanced.Dock = DockStyle.Top;
            panelAdvanced.Name = "panelAdvanced";
            panelAdvanced.Visible = false;

            TitlePanel(panelTitleUV, "panelTitleUV", pictureUV, AppResources.Voltage, labelUVTitle, "Undervolting");

            Note(labelRisky, "labelRisky");
            labelRisky.ForeColor = Color.FromArgb(255, 255, 32, 32);
            labelRisky.Text = "Undervolting is experimental and risky. Too low a value can make the laptop unstable, shut it down or " +
                              "corrupt data. Start small (-10 to -30 mV), test, then go further. A new value only becomes persistent " +
                              "after 30 s without a crash; after a crash it is reset to stock.";

            panelUvRows.AutoSize = true;
            panelUvRows.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelUvRows.Dock = DockStyle.Top;
            panelUvRows.Name = "panelUvRows";

            panelApplyUV.AutoSize = true;
            panelApplyUV.Controls.Add(checkApplyUV);
            panelApplyUV.Dock = DockStyle.Top;
            panelApplyUV.Name = "panelApplyUV";
            panelApplyUV.Padding = new Padding(15, 15, 15, 5);
            ApplyBox(checkApplyUV, "checkApplyUV", "Apply Undervolt");
            checkApplyUV.Dock = DockStyle.Top;

            Note(labelUVStatus, "labelUVStatus");

            panelUVButtons.ColumnCount = 2;
            panelUVButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            panelUVButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            panelUVButtons.Controls.Add(buttonUVReset, 0, 0);
            panelUVButtons.Controls.Add(buttonUVProbe, 1, 0);
            panelUVButtons.Dock = DockStyle.Top;
            panelUVButtons.Name = "panelUVButtons";
            panelUVButtons.Padding = new Padding(10, 5, 10, 5);
            panelUVButtons.RowCount = 1;
            panelUVButtons.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            panelUVButtons.Size = new Size(520, 70);
            SecondaryButton(buttonUVReset, "buttonUVReset", "Reset to stock");
            SecondaryButton(buttonUVProbe, "buttonUVProbe", "Run lock probe");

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

        /// <summary>Grey wrapping note under a section.</summary>
        private static void Note(Label label, string name)
        {
            label.AutoSize = true;
            label.Dock = DockStyle.Top;
            label.ForeColor = SystemColors.GrayText;
            label.MaximumSize = new Size(510, 0);
            label.Name = name;
            label.Padding = new Padding(15, 5, 15, 5);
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
        private TableLayoutPanel panelNav;
        private RButton buttonNavCPU;
        private RButton buttonNavGPU;
        private RButton buttonNavAdvanced;
        private Panel panelPower;
        private Panel panelGPU;
        private Panel panelTitleGPU;
        private PictureBox pictureGPU;
        private Label labelGPUTitle;
        private Panel panelGpuRows;
        private Panel panelApplyGpu;
        private RCheckBox checkApplyGpu;
        private Label labelGpuNote;
        private Panel panelAdvanced;
        private Panel panelTitleUV;
        private PictureBox pictureUV;
        private Label labelUVTitle;
        private Label labelRisky;
        private Panel panelUvRows;
        private Panel panelApplyUV;
        private RCheckBox checkApplyUV;
        private Label labelUVStatus;
        private TableLayoutPanel panelUVButtons;
        private RButton buttonUVReset;
        private RButton buttonUVProbe;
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
