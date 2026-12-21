// Layout ported from G-Helper (https://github.com/seerge/g-helper, app/Extra.Designer.cs), GPL-3.0.
// ASUS-only sections (key bindings, Aura power zones, services, APU memory, cores, ACPI) removed;
// Lenovo toggles take their place. Sizes are in 192-DPI units like G-Helper's designer files.
using LegionMarshal.App.Resources;
using LegionMarshal.App.UI;

namespace LegionMarshal.App.Forms
{
    partial class ExtraForm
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

            panelKeyboardHeader = new Panel();
            pictureKeyboard = new PictureBox();
            labelKeyboardTitle = new Label();
            sliderBacklight = new Slider();
            panelKeyboard = new Panel();
            checkFnLock = new CheckBox();
            checkWinKey = new CheckBox();
            checkTouchpad = new CheckBox();
            checkBacklight = new CheckBox();

            panelPowerHeader = new Panel();
            picturePower = new PictureBox();
            labelPowerTitle = new Label();
            panelUsb = new Panel();
            labelUsb = new Label();
            comboUsb = new RComboBox();
            panelInstantBoot = new Panel();
            labelInstantBoot = new Label();
            comboInstantBoot = new RComboBox();
            panelPower = new Panel();
            checkFlipToStart = new CheckBox();

            panelAutoHeader = new Panel();
            pictureAuto = new PictureBox();
            labelAutoTitle = new Label();
            labelAutoAc = new Label();
            labelAutoBattery = new Label();
            panelAutoMode = new Panel();
            labelAutoMode = new Label();
            comboModeAc = new RComboBox();
            comboModeBattery = new RComboBox();
            panelAutoGame = new Panel();
            labelAutoGame = new Label();
            comboGameAc = new RComboBox();
            comboGameBattery = new RComboBox();
            panelAutoGpu = new Panel();
            labelAutoGpu = new Label();
            comboGpuAc = new RComboBox();
            comboGpuBattery = new RComboBox();
            panelAutoScreen = new Panel();
            labelAutoScreen = new Label();
            comboScreenAc = new RComboBox();
            comboScreenBattery = new RComboBox();
            panelAutoChecks = new Panel();
            checkFnQ = new CheckBox();

            panelSettingsHeader = new Panel();
            pictureSettings = new PictureBox();
            labelSettings = new Label();
            panelSettings = new Panel();

            checkAllowBattery = new CheckBox();
            checkAutoHide = new CheckBox();
            panelOpenKey = new Panel();
            labelOpenKey = new Label();
            buttonOpenKey = new RButton();
            panelKbSpeed = new Panel();
            labelKbSpeed = new Label();
            comboKbSpeed = new RComboBox();
            panelKbDirection = new Panel();
            labelKbDirection = new Label();
            comboKbDirection = new RComboBox();
            panelKbProfile = new Panel();
            labelKbProfile = new Label();
            comboKbProfile = new RComboBox();
            panelKbChecks = new Panel();
            checkKbRandom = new CheckBox();
            checkKbBattery = new CheckBox();
            checkKbSleep = new CheckBox();

            SuspendLayout();

            // ============================ Keyboard ============================
            HeaderPanel(panelKeyboardHeader, "panelKeyboardHeader", pictureKeyboard, AppResources.Keyboard, labelKeyboardTitle, "Keyboard");
            panelKeyboardHeader.Controls.Add(sliderBacklight);

            // White backlight brightness: G-Helper's backlight slider in the header row.
            sliderBacklight.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            sliderBacklight.Location = new Point(433, 5);
            sliderBacklight.Margin = new Padding(0);
            sliderBacklight.Max = 2;
            sliderBacklight.Min = 0;
            sliderBacklight.Name = "sliderBacklight";
            sliderBacklight.Size = new Size(420, 40);
            sliderBacklight.Step = 1;
            sliderBacklight.TabIndex = 50;
            sliderBacklight.Text = "sliderBacklight";
            sliderBacklight.Value = 0;

            SettingsPanel(panelKeyboard, "panelKeyboard", checkBacklight, checkTouchpad, checkWinKey, checkFnLock);
            SettingCheck(checkFnLock, "checkFnLock", "Fn Lock (F1-F12 without Fn)", 1);
            SettingCheck(checkWinKey, "checkWinKey", "Disable Windows key", 2);
            SettingCheck(checkTouchpad, "checkTouchpad", "Disable touchpad", 3);
            SettingCheck(checkBacklight, "checkBacklight", "Keyboard backlight", 4);

            ComboRow(panelKbSpeed, "panelKbSpeed", labelKbSpeed, "Effect speed", comboKbSpeed, "comboKbSpeed", 5);
            ComboRow(panelKbDirection, "panelKbDirection", labelKbDirection, "Effect direction", comboKbDirection, "comboKbDirection", 6);
            ComboRow(panelKbProfile, "panelKbProfile", labelKbProfile, "Keyboard profile (Fn+Space)", comboKbProfile, "comboKbProfile", 7);
            SettingsPanel(panelKbChecks, "panelKbChecks", checkKbSleep, checkKbBattery, checkKbRandom);
            SettingCheck(checkKbRandom, "checkKbRandom", "Random colors", 8);
            SettingCheck(checkKbBattery, "checkKbBattery", "Keyboard light off on battery", 9);
            SettingCheck(checkKbSleep, "checkKbSleep", "Keyboard light off while asleep", 9);

            // ============================ Power ============================
            HeaderPanel(panelPowerHeader, "panelPowerHeader", picturePower, AppResources.Battery, labelPowerTitle, "Power");
            ComboRow(panelUsb, "panelUsb", labelUsb, "Always-On USB", comboUsb, "comboUsb", 10);
            ComboRow(panelInstantBoot, "panelInstantBoot", labelInstantBoot, "Instant Boot (power on when plugged in)", comboInstantBoot, "comboInstantBoot", 11);
            SettingsPanel(panelPower, "panelPower", checkFlipToStart);
            SettingCheck(checkFlipToStart, "checkFlipToStart", "Flip to Start (power on when the lid opens)", 12);

            // ============================ Automations ============================
            HeaderPanel(panelAutoHeader, "panelAutoHeader", pictureAuto, AppResources.Gauge, labelAutoTitle, "Automations");
            ColumnTitle(panelAutoHeader, labelAutoAc, "Plugged in", AcColumn);
            ColumnTitle(panelAutoHeader, labelAutoBattery, "On battery", BatteryColumn);
            PairRow(panelAutoMode, "panelAutoMode", labelAutoMode, "Performance mode", comboModeAc, comboModeBattery, 13);
            PairRow(panelAutoGame, "panelAutoGame", labelAutoGame, "While a game runs", comboGameAc, comboGameBattery, 15);
            PairRow(panelAutoGpu, "panelAutoGpu", labelAutoGpu, "GPU mode", comboGpuAc, comboGpuBattery, 17);
            PairRow(panelAutoScreen, "panelAutoScreen", labelAutoScreen, "Screen refresh rate", comboScreenAc, comboScreenBattery, 19);
            SettingsPanel(panelAutoChecks, "panelAutoChecks", checkFnQ);
            SettingCheck(checkFnQ, "checkFnQ", "Fn+Q also applies custom fans and power limits", 20);

            // ============================ Other ============================
            HeaderPanel(panelSettingsHeader, "panelSettingsHeader", pictureSettings, AppResources.Settings, labelSettings, "Other");
            SettingsPanel(panelSettings, "panelSettings", checkAutoHide, checkAllowBattery);
            SettingCheck(checkAllowBattery, "checkAllowBattery", "Allow Turbo / Extreme / Custom on battery", 21);
            SettingCheck(checkAutoHide, "checkAutoHide", "Hide the window when it loses focus", 22);

            // Shortcut or Fn key that opens the window (ExtraForm.OpenKey.cs).
            panelOpenKey.AutoSize = true;
            panelOpenKey.Controls.Add(buttonOpenKey);
            panelOpenKey.Controls.Add(labelOpenKey);
            panelOpenKey.Dock = DockStyle.Top;
            panelOpenKey.Name = "panelOpenKey";
            panelOpenKey.Padding = new Padding(11, 5, 11, 0);
            panelOpenKey.Size = new Size(870, 62);

            labelOpenKey.AutoSize = true;
            labelOpenKey.Location = new Point(21, 14);
            labelOpenKey.Text = "Shortcut to open the app";

            buttonOpenKey.Activated = false;
            buttonOpenKey.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            buttonOpenKey.BackColor = SystemColors.ControlLight;
            buttonOpenKey.BorderColor = Color.Transparent;
            buttonOpenKey.BorderRadius = 2;
            buttonOpenKey.FlatStyle = FlatStyle.Flat;
            buttonOpenKey.Location = new Point(540, 5);
            buttonOpenKey.Name = "buttonOpenKey";
            buttonOpenKey.Secondary = true;
            buttonOpenKey.Size = new Size(309, 50);
            buttonOpenKey.TabIndex = 23;
            buttonOpenKey.Text = "Ctrl+Shift+F12";
            buttonOpenKey.UseVisualStyleBackColor = false;

            // ============================ Form ============================
            AutoScaleDimensions = new SizeF(192F, 192F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ClientSize = new Size(900, 600);
            // Dock = Top stacks the last added control on top.
            Controls.Add(panelOpenKey);
            Controls.Add(panelSettings);
            Controls.Add(panelSettingsHeader);
            Controls.Add(panelAutoChecks);
            Controls.Add(panelAutoScreen);
            Controls.Add(panelAutoGpu);
            Controls.Add(panelAutoGame);
            Controls.Add(panelAutoMode);
            Controls.Add(panelAutoHeader);
            Controls.Add(panelPower);
            Controls.Add(panelInstantBoot);
            Controls.Add(panelUsb);
            Controls.Add(panelPowerHeader);
            Controls.Add(panelKeyboard);
            Controls.Add(panelKbChecks);
            Controls.Add(panelKbProfile);
            Controls.Add(panelKbDirection);
            Controls.Add(panelKbSpeed);
            Controls.Add(panelKeyboardHeader);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            Margin = new Padding(5, 3, 5, 3);
            MaximizeBox = false;
            MinimizeBox = false;
            MinimumSize = new Size(920, 71);
            Name = "ExtraForm";
            Padding = new Padding(15);
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Extra Settings";

            ResumeLayout(false);
            PerformLayout();
        }

        /// <summary>G-Helper section header: grey strip (Name contains "Header" so the theme colours it), icon, bold title.</summary>
        private static void HeaderPanel(Panel panel, string name, PictureBox picture, Image image, Label title, string text)
        {
            panel.AutoSize = true;
            panel.BackColor = SystemColors.ControlLight;
            panel.Controls.Add(picture);
            panel.Controls.Add(title);
            panel.Dock = DockStyle.Top;
            panel.MinimumSize = new Size(0, 51);
            panel.Name = name;
            panel.Padding = new Padding(11, 5, 11, 5);
            panel.Size = new Size(870, 51);

            picture.BackgroundImage = image;
            picture.BackgroundImageLayout = ImageLayout.Zoom;
            picture.Location = new Point(21, 9);
            picture.Size = new Size(32, 32);
            picture.TabStop = false;

            title.AutoSize = true;
            title.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            title.Location = new Point(56, 8);
            title.Text = text;
        }

        private static void SettingsPanel(Panel panel, string name, params Control[] children)
        {
            panel.AccessibleRole = AccessibleRole.Grouping;
            panel.AutoSize = true;
            panel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            foreach (var c in children) panel.Controls.Add(c);
            panel.Dock = DockStyle.Top;
            panel.Name = name;
            panel.Padding = new Padding(21, 5, 11, 5);
        }

        private static void SettingCheck(CheckBox check, string name, string text, int tabIndex)
        {
            check.AutoSize = true;
            check.Dock = DockStyle.Top;
            check.Margin = new Padding(5, 3, 5, 3);
            check.Name = name;
            check.Padding = new Padding(3);
            check.TabIndex = tabIndex;
            check.Text = text;
            check.UseVisualStyleBackColor = true;
        }

        /// <summary>G-Helper's label + right-anchored combobox row (like "Memory assigned to iGPU").</summary>
        private static void ComboRow(Panel panel, string name, Label label, string text, RComboBox combo, string comboName, int tabIndex,
            int x = 540, int width = 309)
        {
            panel.AutoSize = true;
            panel.Controls.Add(combo);
            panel.Controls.Add(label);
            panel.Dock = DockStyle.Top;
            panel.Name = name;
            panel.Padding = new Padding(11, 5, 11, 0);
            panel.Size = new Size(870, 57);

            label.AutoSize = true;
            label.Location = new Point(21, 11);
            label.Text = text;

            combo.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            combo.BorderColor = Color.White;
            combo.ButtonColor = SystemColors.ControlLight;
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            combo.FlatStyle = FlatStyle.Flat;
            combo.Font = new Font("Segoe UI", 9F);
            combo.Location = new Point(x, 8);
            combo.Margin = new Padding(5, 11, 5, 9);
            combo.Name = comboName;
            combo.Size = new Size(width, 40);
            combo.TabIndex = tabIndex;
        }

        private const int AcColumn = 372;
        private const int BatteryColumn = 614;
        private const int PairWidth = 235;

        private static void ColumnTitle(Panel header, Label label, string text, int x)
        {
            label.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            label.AutoSize = false;
            label.Location = new Point(x, 8);
            label.Size = new Size(PairWidth, 34);
            label.Text = text;
            header.Controls.Add(label);
        }

        /// <summary>A label with two comboboxes: plugged in and on battery.</summary>
        private static void PairRow(Panel panel, string name, Label label, string text, RComboBox ac, RComboBox battery, int tabIndex)
        {
            ComboRow(panel, name, label, text, ac, name + "Ac", tabIndex, AcColumn, PairWidth);
            ComboRow(panel, name, label, text, battery, name + "Battery", tabIndex + 1, BatteryColumn, PairWidth);
            ac.AccessibleName = text + ", plugged in";
            battery.AccessibleName = text + ", on battery";
        }

        private ToolTip toolTip;

        private Panel panelAutoHeader;
        private PictureBox pictureAuto;
        private Label labelAutoTitle;
        private Label labelAutoAc;
        private Label labelAutoBattery;
        private Panel panelAutoMode;
        private Label labelAutoMode;
        private RComboBox comboModeAc;
        private RComboBox comboModeBattery;
        private Panel panelAutoGame;
        private Label labelAutoGame;
        private RComboBox comboGameAc;
        private RComboBox comboGameBattery;
        private Panel panelAutoGpu;
        private Label labelAutoGpu;
        private RComboBox comboGpuAc;
        private RComboBox comboGpuBattery;
        private Panel panelAutoScreen;
        private Label labelAutoScreen;
        private RComboBox comboScreenAc;
        private RComboBox comboScreenBattery;
        private Panel panelAutoChecks;
        private CheckBox checkFnQ;

        private Panel panelKbSpeed;
        private Label labelKbSpeed;
        private RComboBox comboKbSpeed;
        private Panel panelKbDirection;
        private Label labelKbDirection;
        private RComboBox comboKbDirection;
        private Panel panelKbProfile;
        private Label labelKbProfile;
        private RComboBox comboKbProfile;
        private Panel panelKbChecks;
        private CheckBox checkKbRandom;
        private CheckBox checkKbBattery;
        private CheckBox checkKbSleep;

        private Panel panelKeyboardHeader;
        private PictureBox pictureKeyboard;
        private Label labelKeyboardTitle;
        private Slider sliderBacklight;
        private Panel panelKeyboard;
        private CheckBox checkFnLock;
        private CheckBox checkWinKey;
        private CheckBox checkTouchpad;
        private CheckBox checkBacklight;

        private Panel panelPowerHeader;
        private PictureBox picturePower;
        private Label labelPowerTitle;
        private Panel panelUsb;
        private Label labelUsb;
        private RComboBox comboUsb;
        private Panel panelInstantBoot;
        private Label labelInstantBoot;
        private RComboBox comboInstantBoot;
        private Panel panelPower;
        private CheckBox checkFlipToStart;

        private Panel panelSettingsHeader;
        private PictureBox pictureSettings;
        private Label labelSettings;
        private Panel panelSettings;

        private CheckBox checkAllowBattery;
        private CheckBox checkAutoHide;
        private Panel panelOpenKey;
        private Label labelOpenKey;
        private RButton buttonOpenKey;
    }
}
