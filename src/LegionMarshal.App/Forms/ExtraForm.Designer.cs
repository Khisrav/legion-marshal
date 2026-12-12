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

            panelSettingsHeader = new Panel();
            pictureSettings = new PictureBox();
            labelSettings = new Label();
            panelSettings = new Panel();
            checkAutoMode = new CheckBox();
            checkAllowBattery = new CheckBox();
            checkAutoHide = new CheckBox();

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

            // ============================ Power ============================
            HeaderPanel(panelPowerHeader, "panelPowerHeader", picturePower, AppResources.Battery, labelPowerTitle, "Power");
            ComboRow(panelUsb, "panelUsb", labelUsb, "Always-On USB", comboUsb, "comboUsb", 10);
            ComboRow(panelInstantBoot, "panelInstantBoot", labelInstantBoot, "Instant Boot (power on when plugged in)", comboInstantBoot, "comboInstantBoot", 11);
            SettingsPanel(panelPower, "panelPower", checkFlipToStart);
            SettingCheck(checkFlipToStart, "checkFlipToStart", "Flip to Start (power on when the lid opens)", 12);

            // ============================ Other ============================
            HeaderPanel(panelSettingsHeader, "panelSettingsHeader", pictureSettings, AppResources.Settings, labelSettings, "Other");
            SettingsPanel(panelSettings, "panelSettings", checkAutoHide, checkAllowBattery, checkAutoMode);
            SettingCheck(checkAutoMode, "checkAutoMode", "Switch performance mode with the power source", 20);
            SettingCheck(checkAllowBattery, "checkAllowBattery", "Allow Turbo / Extreme / Custom on battery", 21);
            SettingCheck(checkAutoHide, "checkAutoHide", "Hide the window when it loses focus", 22);

            // ============================ Form ============================
            AutoScaleDimensions = new SizeF(192F, 192F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            ClientSize = new Size(900, 600);
            // Dock = Top stacks the last added control on top.
            Controls.Add(panelSettings);
            Controls.Add(panelSettingsHeader);
            Controls.Add(panelPower);
            Controls.Add(panelInstantBoot);
            Controls.Add(panelUsb);
            Controls.Add(panelPowerHeader);
            Controls.Add(panelKeyboard);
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
        private static void ComboRow(Panel panel, string name, Label label, string text, RComboBox combo, string comboName, int tabIndex)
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
            combo.Location = new Point(540, 8);
            combo.Margin = new Padding(5, 11, 5, 9);
            combo.Name = comboName;
            combo.Size = new Size(309, 40);
            combo.TabIndex = tabIndex;
        }

        private ToolTip toolTip;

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
        private CheckBox checkAutoMode;
        private CheckBox checkAllowBattery;
        private CheckBox checkAutoHide;
    }
}
