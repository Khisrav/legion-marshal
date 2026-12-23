// Layout ported from G-Helper (https://github.com/seerge/g-helper, app/Settings.Designer.cs), GPL-3.0.
// ASUS-only sections (Matrix, Slash, Ally, XG Mobile, gamma, rear light, peripherals) removed.
using LegionMarshal.App.Resources;
using LegionMarshal.App.UI;

namespace LegionMarshal.App.Forms
{
    partial class MainForm
    {
        private System.ComponentModel.IContainer components = null!;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            panelPerformance = new Panel();
            tablePerf = new TableLayoutPanel();
            buttonSilent = new RButton();
            buttonBalanced = new RButton();
            buttonTurbo = new RButton();
            buttonExtreme = new RButton();
            buttonFans = new RButton();
            panelCPUTitle = new Panel();
            picturePerf = new PictureBox();
            labelPerf = new Label();
            labelCPUFan = new Label();

            panelGPU = new Panel();
            labelTipGPU = new Label();
            tableGPU = new TableLayoutPanel();
            buttonEco = new RButton();
            buttonStandard = new RButton();
            buttonOptimized = new RButton();
            buttonUltimate = new RButton();
            panelGPUTitle = new Panel();
            pictureGPU = new PictureBox();
            labelGPU = new Label();
            labelGPUFan = new Label();

            panelScreen = new Panel();
            labelTipScreen = new Label();
            tableScreen = new TableLayoutPanel();
            buttonScreenAuto = new RButton();
            button60Hz = new RButton();
            button120Hz = new RButton();
            buttonOverdrive = new RButton();
            panelScreenTitle = new Panel();
            pictureScreen = new PictureBox();
            labelScreen = new Label();
            labelMidFan = new Label();

            panelKeyboard = new Panel();
            labelBacklight = new Label();
            tableLayoutKeyboard = new TableLayoutPanel();
            comboKeyboard = new RComboBox();
            buttonKeyboardColor = new RButton();
            buttonKeyboard = new RButton();
            panelKeyboardTitle = new Panel();
            pictureKeyboard = new PictureBox();
            labelKeyboard = new Label();
            buttonFnLock = new RButton();

            panelBattery = new Panel();
            sliderBattery = new Slider();
            panelBatteryTitle = new Panel();
            pictureBattery = new PictureBox();
            labelBatteryTitle = new Label();
            labelBattery = new Label();

            panelStartup = new Panel();
            checkStartup = new CheckBox();
            labelCharge = new Label();

            panelVersion = new Panel();
            labelVersion = new Label();
            buttonTopmost = new RButton();

            panelFooter = new Panel();
            tableButtons = new TableLayoutPanel();
            buttonAbout = new RButton();
            buttonDiagnostics = new RButton();
            buttonQuit = new RButton();

            panelPerformance.SuspendLayout();
            tablePerf.SuspendLayout();
            panelCPUTitle.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)picturePerf).BeginInit();
            panelGPU.SuspendLayout();
            tableGPU.SuspendLayout();
            panelGPUTitle.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureGPU).BeginInit();
            panelScreen.SuspendLayout();
            tableScreen.SuspendLayout();
            panelScreenTitle.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureScreen).BeginInit();
            panelKeyboard.SuspendLayout();
            tableLayoutKeyboard.SuspendLayout();
            panelKeyboardTitle.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureKeyboard).BeginInit();
            panelBattery.SuspendLayout();
            panelBatteryTitle.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)pictureBattery).BeginInit();
            panelStartup.SuspendLayout();
            panelVersion.SuspendLayout();
            panelFooter.SuspendLayout();
            tableButtons.SuspendLayout();
            SuspendLayout();

            // ============================ Performance ============================
            panelPerformance.AccessibleRole = AccessibleRole.Grouping;
            panelPerformance.AutoSize = true;
            panelPerformance.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelPerformance.Controls.Add(tablePerf);
            panelPerformance.Controls.Add(panelCPUTitle);
            panelPerformance.Dock = DockStyle.Top;
            panelPerformance.Margin = new Padding(0);
            panelPerformance.Name = "panelPerformance";
            panelPerformance.Padding = new Padding(20);
            panelPerformance.Size = new Size(827, 208);
            panelPerformance.TabIndex = 0;
            panelPerformance.TabStop = true;

            tablePerf.AutoSize = true;
            tablePerf.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tablePerf.ColumnCount = 5;
            tablePerf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tablePerf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tablePerf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tablePerf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tablePerf.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            tablePerf.Controls.Add(buttonSilent, 0, 0);
            tablePerf.Controls.Add(buttonBalanced, 1, 0);
            tablePerf.Controls.Add(buttonTurbo, 2, 0);
            tablePerf.Controls.Add(buttonExtreme, 3, 0);
            tablePerf.Controls.Add(buttonFans, 4, 0);
            tablePerf.Dock = DockStyle.Top;
            tablePerf.Margin = new Padding(8, 4, 8, 4);
            tablePerf.Name = "tablePerf";
            tablePerf.RowCount = 1;
            tablePerf.RowStyles.Add(new RowStyle(SizeType.Absolute, 128F));
            tablePerf.Size = new Size(787, 128);
            tablePerf.TabIndex = 29;

            ModeButton(buttonSilent, "buttonSilent", "&Silent", AppResources.Silent, 1);
            ModeButton(buttonBalanced, "buttonBalanced", "&Balanced", AppResources.Balanced, 1);
            ModeButton(buttonTurbo, "buttonTurbo", "&Turbo", AppResources.Turbo, 2);
            ModeButton(buttonExtreme, "buttonExtreme", "E&xtreme", AppResources.Turbo, 3);
            ModeButton(buttonFans, "buttonFans", "&Fans + Power", AppResources.Fans, 3);

            TitlePanel(panelCPUTitle, "panelCPUTitle", picturePerf, AppResources.Gauge, labelPerf, "Performance Mode", labelCPUFan);

            // ============================ GPU ============================
            panelGPU.AccessibleRole = AccessibleRole.Grouping;
            panelGPU.AutoSize = true;
            panelGPU.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelGPU.Controls.Add(labelTipGPU);
            panelGPU.Controls.Add(tableGPU);
            panelGPU.Controls.Add(panelGPUTitle);
            panelGPU.Dock = DockStyle.Top;
            panelGPU.Margin = new Padding(0);
            panelGPU.Name = "panelGPU";
            panelGPU.Padding = new Padding(20, 20, 20, 0);
            panelGPU.Size = new Size(827, 232);
            panelGPU.TabIndex = 1;
            panelGPU.TabStop = true;

            TipLabel(labelTipGPU, "labelTipGPU");

            tableGPU.AutoSize = true;
            tableGPU.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tableGPU.ColumnCount = 4;
            tableGPU.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tableGPU.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tableGPU.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tableGPU.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tableGPU.Controls.Add(buttonEco, 0, 0);
            tableGPU.Controls.Add(buttonStandard, 1, 0);
            tableGPU.Controls.Add(buttonOptimized, 2, 0);
            tableGPU.Controls.Add(buttonUltimate, 3, 0);
            tableGPU.Dock = DockStyle.Top;
            tableGPU.Margin = new Padding(8, 4, 8, 4);
            tableGPU.Name = "tableGPU";
            tableGPU.RowCount = 1;
            tableGPU.RowStyles.Add(new RowStyle(SizeType.Absolute, 128F));
            tableGPU.Size = new Size(787, 128);
            tableGPU.TabIndex = 16;

            ModeButton(buttonEco, "buttonEco", "Eco", AppResources.Eco, 4);
            ModeButton(buttonStandard, "buttonStandard", "Standard", AppResources.Standard, 5);
            ModeButton(buttonOptimized, "buttonOptimized", "Optimized", AppResources.Optimized, 7);
            ModeButton(buttonUltimate, "buttonUltimate", "Ultimate", AppResources.Ultimate, 6);
            buttonEco.Dock = buttonStandard.Dock = buttonOptimized.Dock = buttonUltimate.Dock = DockStyle.Top;
            buttonEco.Size = buttonStandard.Size = buttonOptimized.Size = buttonUltimate.Size = new Size(188, 120);

            TitlePanel(panelGPUTitle, "panelGPUTitle", pictureGPU, AppResources.Gpu, labelGPU, "GPU Mode", labelGPUFan);

            // ============================ Screen ============================
            panelScreen.AccessibleRole = AccessibleRole.Grouping;
            panelScreen.AutoSize = true;
            panelScreen.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelScreen.Controls.Add(labelTipScreen);
            panelScreen.Controls.Add(tableScreen);
            panelScreen.Controls.Add(panelScreenTitle);
            panelScreen.Dock = DockStyle.Top;
            panelScreen.Margin = new Padding(0);
            panelScreen.Name = "panelScreen";
            panelScreen.Padding = new Padding(20, 11, 20, 0);
            panelScreen.Size = new Size(827, 187);
            panelScreen.TabIndex = 2;
            panelScreen.TabStop = true;

            TipLabel(labelTipScreen, "labelTipScreen");

            tableScreen.AutoSize = true;
            tableScreen.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tableScreen.ColumnCount = 4;
            tableScreen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tableScreen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tableScreen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tableScreen.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            tableScreen.Controls.Add(buttonScreenAuto, 0, 0);
            tableScreen.Controls.Add(button60Hz, 1, 0);
            tableScreen.Controls.Add(button120Hz, 2, 0);
            tableScreen.Controls.Add(buttonOverdrive, 3, 0);
            tableScreen.Dock = DockStyle.Top;
            tableScreen.Margin = new Padding(8, 4, 8, 4);
            tableScreen.Name = "tableScreen";
            tableScreen.RowCount = 1;
            tableScreen.RowStyles.Add(new RowStyle(SizeType.Absolute, 80F));
            tableScreen.Size = new Size(787, 80);
            tableScreen.TabIndex = 23;

            ScreenButton(buttonScreenAuto, "buttonScreenAuto", "Auto", 9);
            ScreenButton(button60Hz, "button60Hz", "60Hz", 10);
            ScreenButton(button120Hz, "button120Hz", "Max Hz", 11);
            ScreenButton(buttonOverdrive, "buttonOverdrive", "Overdrive", 12);

            TitlePanel(panelScreenTitle, "panelScreenTitle", pictureScreen, AppResources.Screen, labelScreen, "Laptop Screen", labelMidFan);
            labelMidFan.Location = new Point(500, 0);
            labelMidFan.Size = new Size(285, 35);

            // ============================ Keyboard ============================
            panelKeyboard.AccessibleRole = AccessibleRole.Grouping;
            panelKeyboard.AutoSize = true;
            panelKeyboard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelKeyboard.Controls.Add(labelBacklight);
            panelKeyboard.Controls.Add(tableLayoutKeyboard);
            panelKeyboard.Controls.Add(panelKeyboardTitle);
            panelKeyboard.Dock = DockStyle.Top;
            panelKeyboard.Margin = new Padding(0);
            panelKeyboard.Name = "panelKeyboard";
            panelKeyboard.Padding = new Padding(20, 20, 20, 0);
            panelKeyboard.Size = new Size(827, 146);
            panelKeyboard.TabIndex = 6;
            panelKeyboard.TabStop = true;

            labelBacklight.Cursor = Cursors.Hand;
            labelBacklight.Dock = DockStyle.Top;
            labelBacklight.Font = new Font("Segoe UI", 9F);
            labelBacklight.ForeColor = SystemColors.GrayText;
            labelBacklight.Margin = new Padding(4, 0, 4, 0);
            labelBacklight.Name = "labelBacklight";
            labelBacklight.Padding = new Padding(4, 0, 4, 0);
            labelBacklight.Size = new Size(787, 34);
            labelBacklight.TabIndex = 43;

            tableLayoutKeyboard.AutoSize = true;
            tableLayoutKeyboard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            tableLayoutKeyboard.ColumnCount = 3;
            tableLayoutKeyboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
            tableLayoutKeyboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
            tableLayoutKeyboard.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
            tableLayoutKeyboard.Controls.Add(comboKeyboard, 0, 0);
            tableLayoutKeyboard.Controls.Add(buttonKeyboardColor, 1, 0);
            tableLayoutKeyboard.Controls.Add(buttonKeyboard, 2, 0);
            tableLayoutKeyboard.Dock = DockStyle.Top;
            tableLayoutKeyboard.Margin = new Padding(8, 4, 8, 4);
            tableLayoutKeyboard.Name = "tableLayoutKeyboard";
            tableLayoutKeyboard.RowCount = 1;
            tableLayoutKeyboard.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tableLayoutKeyboard.Size = new Size(787, 52);
            tableLayoutKeyboard.TabIndex = 39;

            comboKeyboard.BorderColor = Color.White;
            comboKeyboard.ButtonColor = Color.FromArgb(255, 255, 255);
            comboKeyboard.Dock = DockStyle.Top;
            comboKeyboard.FlatStyle = FlatStyle.Flat;
            comboKeyboard.Font = new Font("Segoe UI", 9F);
            comboKeyboard.FormattingEnabled = true;
            comboKeyboard.Items.AddRange(new object[] { "Static", "Breathe", "Wave", "Color cycle" });
            comboKeyboard.Margin = new Padding(7, 7, 7, 4);
            comboKeyboard.Name = "comboKeyboard";
            comboKeyboard.Size = new Size(248, 40);
            comboKeyboard.TabIndex = 13;

            buttonKeyboardColor.Activated = false;
            buttonKeyboardColor.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttonKeyboardColor.BackColor = SystemColors.ButtonHighlight;
            buttonKeyboardColor.BorderColor = Color.Transparent;
            buttonKeyboardColor.BorderRadius = 2;
            buttonKeyboardColor.Dock = DockStyle.Top;
            buttonKeyboardColor.FlatStyle = FlatStyle.Flat;
            buttonKeyboardColor.ForeColor = SystemColors.ControlText;
            buttonKeyboardColor.Margin = new Padding(4);
            buttonKeyboardColor.Name = "buttonKeyboardColor";
            buttonKeyboardColor.Secondary = false;
            buttonKeyboardColor.Size = new Size(254, 48);
            buttonKeyboardColor.TabIndex = 14;
            buttonKeyboardColor.Text = "Color";
            buttonKeyboardColor.UseVisualStyleBackColor = false;

            buttonKeyboard.Activated = false;
            buttonKeyboard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttonKeyboard.BackColor = SystemColors.ControlLight;
            buttonKeyboard.BorderColor = Color.Transparent;
            buttonKeyboard.BorderRadius = 2;
            buttonKeyboard.Dock = DockStyle.Top;
            buttonKeyboard.FlatAppearance.BorderSize = 0;
            buttonKeyboard.FlatStyle = FlatStyle.Flat;
            buttonKeyboard.Image = AppResources.Settings;
            buttonKeyboard.ImageAlign = ContentAlignment.MiddleRight;
            buttonKeyboard.Margin = new Padding(4);
            buttonKeyboard.Name = "buttonKeyboard";
            buttonKeyboard.Secondary = true;
            buttonKeyboard.Size = new Size(255, 48);
            buttonKeyboard.TabIndex = 37;
            buttonKeyboard.Text = "&Extra";
            buttonKeyboard.TextImageRelation = TextImageRelation.ImageBeforeText;
            buttonKeyboard.UseVisualStyleBackColor = false;

            panelKeyboardTitle.Controls.Add(buttonFnLock);
            panelKeyboardTitle.Controls.Add(pictureKeyboard);
            panelKeyboardTitle.Controls.Add(labelKeyboard);
            panelKeyboardTitle.Dock = DockStyle.Top;
            panelKeyboardTitle.Margin = new Padding(0);
            panelKeyboardTitle.Name = "panelKeyboardTitle";
            panelKeyboardTitle.Padding = new Padding(0, 0, 4, 0);
            panelKeyboardTitle.Size = new Size(787, 40);
            panelKeyboardTitle.TabIndex = 40;

            buttonFnLock.Activated = false;
            buttonFnLock.BackColor = SystemColors.ControlLight;
            buttonFnLock.BorderColor = Color.Transparent;
            buttonFnLock.BorderRadius = 2;
            buttonFnLock.Borderless = true;
            buttonFnLock.Dock = DockStyle.Right;
            buttonFnLock.FlatAppearance.BorderSize = 0;
            buttonFnLock.FlatStyle = FlatStyle.Flat;
            buttonFnLock.Font = new Font("Segoe UI", 7.125F, FontStyle.Bold);
            buttonFnLock.ForeColor = SystemColors.ControlDark;
            buttonFnLock.Margin = new Padding(0);
            buttonFnLock.Name = "buttonFnLock";
            buttonFnLock.Secondary = true;
            buttonFnLock.Size = new Size(124, 40);
            buttonFnLock.TabIndex = 4;
            buttonFnLock.Text = "FN-Lock";
            buttonFnLock.UseVisualStyleBackColor = false;

            pictureKeyboard.BackgroundImage = AppResources.Keyboard;
            pictureKeyboard.BackgroundImageLayout = ImageLayout.Zoom;
            pictureKeyboard.Location = new Point(8, 0);
            pictureKeyboard.Margin = new Padding(4);
            pictureKeyboard.Name = "pictureKeyboard";
            pictureKeyboard.Size = new Size(32, 32);
            pictureKeyboard.TabStop = false;

            labelKeyboard.AutoSize = true;
            labelKeyboard.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            labelKeyboard.Location = new Point(43, 0);
            labelKeyboard.Margin = new Padding(4, 0, 4, 0);
            labelKeyboard.Name = "labelKeyboard";
            labelKeyboard.Size = new Size(210, 32);
            labelKeyboard.TabIndex = 34;
            labelKeyboard.Text = "Laptop Keyboard";

            // ============================ Battery ============================
            panelBattery.AutoSize = true;
            panelBattery.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelBattery.Controls.Add(sliderBattery);
            panelBattery.Controls.Add(panelBatteryTitle);
            panelBattery.Dock = DockStyle.Top;
            panelBattery.Margin = new Padding(0);
            panelBattery.Name = "panelBattery";
            panelBattery.Padding = new Padding(20, 15, 20, 0);
            panelBattery.Size = new Size(827, 104);
            panelBattery.TabIndex = 8;

            // Lenovo firmware has no arbitrary charge limit: 0 = Conservation, 1 = Normal, 2 = Rapid Charge.
            sliderBattery.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            sliderBattery.Location = new Point(20, 60);
            sliderBattery.Margin = new Padding(4);
            sliderBattery.Max = 2;
            sliderBattery.Min = 0;
            sliderBattery.Name = "sliderBattery";
            sliderBattery.Size = new Size(787, 40);
            sliderBattery.Step = 1;
            sliderBattery.TabIndex = 20;
            sliderBattery.Text = "sliderBattery";
            sliderBattery.Value = 1;

            panelBatteryTitle.Controls.Add(labelBattery);
            panelBatteryTitle.Controls.Add(pictureBattery);
            panelBatteryTitle.Controls.Add(labelBatteryTitle);
            panelBatteryTitle.Dock = DockStyle.Top;
            panelBatteryTitle.Margin = new Padding(4);
            panelBatteryTitle.Name = "panelBatteryTitle";
            panelBatteryTitle.Padding = new Padding(0, 0, 0, 4);
            panelBatteryTitle.Size = new Size(787, 44);
            panelBatteryTitle.TabIndex = 40;

            labelBattery.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            labelBattery.Location = new Point(455, 0);
            labelBattery.Margin = new Padding(8, 0, 8, 0);
            labelBattery.Name = "labelBattery";
            labelBattery.Size = new Size(324, 36);
            labelBattery.TabIndex = 39;
            labelBattery.TextAlign = ContentAlignment.TopRight;

            pictureBattery.BackgroundImage = AppResources.Battery;
            pictureBattery.BackgroundImageLayout = ImageLayout.Zoom;
            pictureBattery.Location = new Point(8, 3);
            pictureBattery.Margin = new Padding(4);
            pictureBattery.Name = "pictureBattery";
            pictureBattery.Size = new Size(32, 32);
            pictureBattery.TabStop = false;

            labelBatteryTitle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            labelBatteryTitle.Location = new Point(43, 0);
            labelBatteryTitle.Margin = new Padding(8, 0, 8, 0);
            labelBatteryTitle.Name = "labelBatteryTitle";
            labelBatteryTitle.Size = new Size(467, 32);
            labelBatteryTitle.TabIndex = 37;
            labelBatteryTitle.Text = "Battery Charging";

            // ============================ Startup ============================
            panelStartup.Controls.Add(labelCharge);
            panelStartup.Controls.Add(checkStartup);
            panelStartup.Dock = DockStyle.Top;
            panelStartup.Margin = new Padding(0);
            panelStartup.Name = "panelStartup";
            panelStartup.Padding = new Padding(20, 0, 20, 0);
            panelStartup.Size = new Size(827, 50);
            panelStartup.TabIndex = 9;

            checkStartup.AutoSize = true;
            checkStartup.Dock = DockStyle.Left;
            checkStartup.Margin = new Padding(11, 5, 11, 5);
            checkStartup.Name = "checkStartup";
            checkStartup.Padding = new Padding(10, 0, 0, 0);
            checkStartup.Size = new Size(216, 50);
            checkStartup.TabIndex = 21;
            checkStartup.Text = "Run on Startup";
            checkStartup.UseVisualStyleBackColor = true;

            labelCharge.Dock = DockStyle.Right;
            labelCharge.ForeColor = SystemColors.ControlDark;
            labelCharge.Margin = new Padding(0);
            labelCharge.Name = "labelCharge";
            labelCharge.Size = new Size(365, 50);
            labelCharge.TabIndex = 40;
            labelCharge.TextAlign = ContentAlignment.MiddleRight;

            // ============================ Version ============================
            panelVersion.AutoSize = true;
            panelVersion.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelVersion.Controls.Add(labelVersion);
            panelVersion.Controls.Add(buttonTopmost);
            panelVersion.Dock = DockStyle.Top;
            panelVersion.MinimumSize = new Size(0, 50);
            panelVersion.Name = "panelVersion";
            panelVersion.Padding = new Padding(20, 5, 24, 5);
            panelVersion.Size = new Size(827, 50);
            panelVersion.TabIndex = 10;

            labelVersion.Cursor = Cursors.Hand;
            labelVersion.Dock = DockStyle.Left;
            labelVersion.Font = new Font("Segoe UI", 9F, FontStyle.Underline);
            labelVersion.ForeColor = SystemColors.ControlDark;
            labelVersion.Margin = new Padding(0);
            labelVersion.Name = "labelVersion";
            labelVersion.Padding = new Padding(5, 0, 5, 0);
            labelVersion.Size = new Size(460, 40);
            labelVersion.TabIndex = 38;
            labelVersion.Text = "v.0";
            labelVersion.TextAlign = ContentAlignment.MiddleLeft;

            // Pin: keeps the window (and its Extra / Fans windows) above other windows. Styled like FN-Lock.
            buttonTopmost.Activated = false;
            buttonTopmost.BackColor = SystemColors.ControlLight;
            buttonTopmost.BorderColor = Color.Transparent;
            buttonTopmost.BorderRadius = 2;
            buttonTopmost.Borderless = true;
            buttonTopmost.Dock = DockStyle.Right;
            buttonTopmost.FlatAppearance.BorderSize = 0;
            buttonTopmost.FlatStyle = FlatStyle.Flat;
            buttonTopmost.Font = new Font("Segoe UI", 7.125F, FontStyle.Bold);
            buttonTopmost.ForeColor = SystemColors.ControlDark;
            buttonTopmost.Margin = new Padding(0);
            buttonTopmost.Name = "buttonTopmost";
            buttonTopmost.Secondary = true;
            buttonTopmost.Size = new Size(220, 40);
            buttonTopmost.TabIndex = 39;
            buttonTopmost.Text = "Keep on top";
            buttonTopmost.UseVisualStyleBackColor = false;

            // ============================ Footer ============================
            panelFooter.AutoSize = true;
            panelFooter.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            panelFooter.Controls.Add(tableButtons);
            panelFooter.Dock = DockStyle.Top;
            panelFooter.Margin = new Padding(0);
            panelFooter.Name = "panelFooter";
            panelFooter.Padding = new Padding(20, 10, 20, 20);
            panelFooter.Size = new Size(827, 88);
            panelFooter.TabIndex = 11;

            tableButtons.AutoSize = true;
            tableButtons.ColumnCount = 3;
            tableButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333321F));
            tableButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333321F));
            tableButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.3333321F));
            tableButtons.Controls.Add(buttonAbout, 0, 0);
            tableButtons.Controls.Add(buttonDiagnostics, 1, 0);
            tableButtons.Controls.Add(buttonQuit, 2, 0);
            tableButtons.Dock = DockStyle.Top;
            tableButtons.Margin = new Padding(8, 4, 8, 4);
            tableButtons.Name = "tableButtons";
            tableButtons.RowCount = 1;
            tableButtons.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            tableButtons.Size = new Size(787, 58);
            tableButtons.TabIndex = 25;

            FooterButton(buttonAbout, "buttonAbout", "&About", AppResources.Help, 3);
            FooterButton(buttonDiagnostics, "buttonDiagnostics", "&Diagnostics", AppResources.Search, 1);
            FooterButton(buttonQuit, "buttonQuit", "&Quit", AppResources.Quit, 2);
            buttonQuit.TextAlign = ContentAlignment.MiddleRight;

            // ============================ Form ============================
            AutoScaleDimensions = new SizeF(192F, 192F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ClientSize = new Size(849, 1200);
            Controls.Add(panelFooter);
            Controls.Add(panelVersion);
            Controls.Add(panelStartup);
            Controls.Add(panelBattery);
            Controls.Add(panelKeyboard);
            Controls.Add(panelScreen);
            Controls.Add(panelGPU);
            Controls.Add(panelPerformance);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            Margin = new Padding(8, 4, 8, 4);
            MaximizeBox = false;
            MinimizeBox = false;
            MinimumSize = new Size(821, 71);
            Name = "MainForm";
            Padding = new Padding(11);
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Legion Marshal";

            panelPerformance.ResumeLayout(false);
            panelPerformance.PerformLayout();
            tablePerf.ResumeLayout(false);
            panelCPUTitle.ResumeLayout(false);
            panelCPUTitle.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)picturePerf).EndInit();
            panelGPU.ResumeLayout(false);
            panelGPU.PerformLayout();
            tableGPU.ResumeLayout(false);
            panelGPUTitle.ResumeLayout(false);
            panelGPUTitle.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)pictureGPU).EndInit();
            panelScreen.ResumeLayout(false);
            panelScreen.PerformLayout();
            tableScreen.ResumeLayout(false);
            panelScreenTitle.ResumeLayout(false);
            panelScreenTitle.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)pictureScreen).EndInit();
            panelKeyboard.ResumeLayout(false);
            panelKeyboard.PerformLayout();
            tableLayoutKeyboard.ResumeLayout(false);
            panelKeyboardTitle.ResumeLayout(false);
            panelKeyboardTitle.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)pictureKeyboard).EndInit();
            panelBattery.ResumeLayout(false);
            panelBatteryTitle.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)pictureBattery).EndInit();
            panelStartup.ResumeLayout(false);
            panelStartup.PerformLayout();
            panelVersion.ResumeLayout(false);
            panelFooter.ResumeLayout(false);
            panelFooter.PerformLayout();
            tableButtons.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();
        }

        // Shared G-Helper button/title styles, kept in one place instead of repeated per control.

        private static void ModeButton(RButton b, string name, string text, Image image, int tabIndex)
        {
            b.Activated = false;
            b.BackColor = SystemColors.ControlLightLight;
            b.BackgroundImageLayout = ImageLayout.None;
            b.BorderColor = Color.Transparent;
            b.BorderRadius = 5;
            b.Dock = DockStyle.Fill;
            b.FlatAppearance.BorderSize = 0;
            b.FlatStyle = FlatStyle.Flat;
            b.ForeColor = SystemColors.ControlText;
            b.Image = image;
            b.ImageAlign = ContentAlignment.BottomCenter;
            b.Margin = new Padding(4);
            b.Name = name;
            b.Secondary = false;
            b.Size = new Size(188, 120);
            b.TabIndex = tabIndex;
            b.Text = text;
            b.TextImageRelation = TextImageRelation.ImageAboveText;
            b.UseVisualStyleBackColor = false;
        }

        private static void ScreenButton(RButton b, string name, string text, int tabIndex)
        {
            b.Activated = false;
            b.BackColor = SystemColors.ControlLightLight;
            b.BorderColor = Color.Transparent;
            b.BorderRadius = 5;
            b.CausesValidation = false;
            b.Dock = DockStyle.Fill;
            b.FlatAppearance.BorderSize = 0;
            b.FlatStyle = FlatStyle.Flat;
            b.ForeColor = SystemColors.ControlText;
            b.Margin = new Padding(4);
            b.Name = name;
            b.Secondary = false;
            b.Size = new Size(188, 72);
            b.TabIndex = tabIndex;
            b.Text = text;
            b.UseVisualStyleBackColor = false;
        }

        private static void FooterButton(RButton b, string name, string text, Image image, int tabIndex)
        {
            b.Activated = false;
            b.BackColor = SystemColors.ControlLight;
            b.BorderColor = Color.Transparent;
            b.BorderRadius = 2;
            b.Dock = DockStyle.Top;
            b.FlatStyle = FlatStyle.Flat;
            b.Image = image;
            b.ImageAlign = ContentAlignment.MiddleRight;
            b.Margin = new Padding(4, 5, 4, 5);
            b.Name = name;
            b.Secondary = true;
            b.Size = new Size(254, 48);
            b.TabIndex = tabIndex;
            b.Text = text;
            b.TextImageRelation = TextImageRelation.ImageBeforeText;
            b.UseVisualStyleBackColor = false;
        }

        private static void TipLabel(Label l, string name)
        {
            l.Dock = DockStyle.Top;
            l.ForeColor = SystemColors.GrayText;
            l.Margin = new Padding(4, 0, 4, 0);
            l.Name = name;
            l.Size = new Size(787, 36);
            l.TabIndex = 20;
        }

        private static void TitlePanel(Panel panel, string name, PictureBox picture, Image image, Label title, string text, Label right)
        {
            panel.Controls.Add(picture);
            panel.Controls.Add(title);
            panel.Controls.Add(right);
            panel.Dock = DockStyle.Top;
            panel.Margin = new Padding(4);
            panel.Name = name;
            panel.Size = new Size(787, 40);

            picture.BackgroundImage = image;
            picture.BackgroundImageLayout = ImageLayout.Zoom;
            picture.Location = new Point(8, 0);
            picture.Margin = new Padding(4);
            picture.Size = new Size(32, 32);
            picture.TabStop = false;

            title.AutoSize = true;
            title.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            title.Location = new Point(40, 0);
            title.Margin = new Padding(8, 0, 8, 0);
            title.Size = new Size(234, 32);
            title.Text = text;
            title.BringToFront(); // the right-hand sensor label overlaps; the title wins

            right.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            right.Location = new Point(387, 0);
            right.Margin = new Padding(8, 0, 8, 0);
            right.Size = new Size(400, 36);
            right.TextAlign = ContentAlignment.TopRight;
        }

        #endregion

        private Panel panelPerformance;
        private TableLayoutPanel tablePerf;
        private RButton buttonSilent;
        private RButton buttonBalanced;
        private RButton buttonTurbo;
        private RButton buttonExtreme;
        private RButton buttonFans;
        private Panel panelCPUTitle;
        private PictureBox picturePerf;
        private Label labelPerf;
        private Label labelCPUFan;

        private Panel panelGPU;
        private Label labelTipGPU;
        private TableLayoutPanel tableGPU;
        private RButton buttonEco;
        private RButton buttonStandard;
        private RButton buttonOptimized;
        private RButton buttonUltimate;
        private Panel panelGPUTitle;
        private PictureBox pictureGPU;
        private Label labelGPU;
        private Label labelGPUFan;

        private Panel panelScreen;
        private Label labelTipScreen;
        private TableLayoutPanel tableScreen;
        private RButton buttonScreenAuto;
        private RButton button60Hz;
        private RButton button120Hz;
        private RButton buttonOverdrive;
        private Panel panelScreenTitle;
        private PictureBox pictureScreen;
        private Label labelScreen;
        private Label labelMidFan;

        private Panel panelKeyboard;
        private Label labelBacklight;
        private TableLayoutPanel tableLayoutKeyboard;
        private RComboBox comboKeyboard;
        private RButton buttonKeyboardColor;
        private RButton buttonKeyboard;
        private Panel panelKeyboardTitle;
        private PictureBox pictureKeyboard;
        private Label labelKeyboard;
        private RButton buttonFnLock;

        private Panel panelBattery;
        private Slider sliderBattery;
        private Panel panelBatteryTitle;
        private PictureBox pictureBattery;
        private Label labelBatteryTitle;
        private Label labelBattery;

        private Panel panelStartup;
        private CheckBox checkStartup;
        private Label labelCharge;

        private Panel panelVersion;
        private Label labelVersion;
        private RButton buttonTopmost;

        private Panel panelFooter;
        private TableLayoutPanel tableButtons;
        private RButton buttonAbout;
        private RButton buttonDiagnostics;
        private RButton buttonQuit;
    }
}
