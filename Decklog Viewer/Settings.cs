// Saved settings, the Settings window and the light/dark colours.
using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace DeckViewer
{
    public class Settings
    {
        public static readonly string[] SiteKeys = { "en", "jp", "ja" };
        public static readonly string[] SiteNames = { "EN", "JP", "JP (EN Site)" };

        public string site { get; set; }     // used for a bare deck code; a full link names its own site
        public string theme { get; set; }    // "light" or "dark"
        public bool compare { get; set; }    // show a second deck beside the large card
        public bool highlight { get; set; }  // when comparing, mark cards whose number of copies differs

        public Settings() { site = "en"; theme = "light"; }

        public bool Dark { get { return theme == "dark"; } }
        public string SiteName { get { return SiteNames[Math.Max(0, Array.IndexOf(SiteKeys, site))]; } }

        // A missing or damaged file simply gives the defaults.
        public static Settings Load(string path)
        {
            var result = new Settings();
            try
            {
                var saved = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(path, Encoding.UTF8));
                if (Array.IndexOf(SiteKeys, saved.site) >= 0) result.site = saved.site;
                if (saved.theme == "dark") result.theme = "dark";
                result.compare = saved.compare;
                result.highlight = saved.highlight;
            }
            catch (Exception) { }
            return result;
        }

        public void Save(string path)
        {
            File.WriteAllText(path, new JavaScriptSerializer().Serialize(new { site, theme, compare, highlight }), new UTF8Encoding(false));
        }
    }

    public static class Theme
    {
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string app, string idList);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static readonly Color DarkBack = Color.FromArgb(29, 31, 38);
        public static readonly Color DarkField = Color.FromArgb(43, 46, 56);
        public static readonly Color DarkBorder = Color.FromArgb(78, 83, 98);
        public static readonly Color DarkText = Color.FromArgb(232, 232, 234);

        public static void Apply(Form form, bool dark)
        {
            form.BackColor = dark ? DarkBack : SystemColors.Control;
            form.ForeColor = dark ? DarkText : SystemColors.ControlText;
            // Title bar (Windows 10 2004 and later; ignored elsewhere).
            var on = dark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, 20, ref on, sizeof(int));
            foreach (Control child in form.Controls) Paint(child, dark);
            form.Invalidate(true);
        }

        static void Paint(Control control, bool dark)
        {
            var back = dark ? DarkBack : SystemColors.Control;
            var text = dark ? DarkText : SystemColors.ControlText;

            var button = control as Button;
            var combo = control as ComboBox;
            var box = control as TextBox;
            if (button != null)
            {
                var plain = "icon".Equals(button.Tag);      // the small borderless rotate button
                button.ForeColor = text;
                button.FlatStyle = dark || plain ? FlatStyle.Flat : FlatStyle.Standard;
                button.FlatAppearance.BorderSize = plain ? 0 : 1;
                button.FlatAppearance.BorderColor = DarkBorder;
                button.BackColor = dark ? (plain ? DarkBack : DarkField) : SystemColors.Control;
                if (!dark) button.UseVisualStyleBackColor = true;
            }
            else if (combo != null)
            {
                combo.FlatStyle = dark ? FlatStyle.Flat : FlatStyle.Standard;
                combo.BackColor = dark ? DarkField : SystemColors.Window;
                combo.ForeColor = dark ? DarkText : SystemColors.WindowText;
                SetWindowTheme(combo.Handle, dark ? "DarkMode_CFD" : null, null);
            }
            else if (box != null)
            {
                box.BorderStyle = dark ? BorderStyle.FixedSingle : BorderStyle.Fixed3D;
                box.BackColor = dark ? DarkField : SystemColors.Window;
                box.ForeColor = dark ? DarkText : SystemColors.WindowText;
            }
            else if (control is ListView)
            {
                control.BackColor = dark ? DarkBack : SystemColors.Window;
                control.ForeColor = dark ? DarkText : SystemColors.WindowText;
                SetWindowTheme(control.Handle, dark ? "DarkMode_ItemsView" : null, null);  // headings, scroll bars
            }
            else if (control is PictureBox)
            {
                control.BackColor = dark ? Color.FromArgb(17, 18, 23) : Color.FromArgb(225, 227, 232);
            }
            else
            {
                control.BackColor = back;
                control.ForeColor = text;
            }

            foreach (Control child in control.Controls) Paint(child, dark);
        }
    }

    public class SettingsForm : Form
    {
        readonly ComboBox site = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly ComboBox theme = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly ComboBox second = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        readonly ComboBox differences = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };

        public SettingsForm(Settings current, float scale)
        {
            Func<int, int> px = v => (int)(v * scale);
            Text = "Settings";
            Font = new Font("Segoe UI", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(px(360), px(198));

            site.Items.AddRange(Settings.SiteNames);
            site.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.SiteKeys, current.site));
            theme.Items.AddRange(new object[] { "Light", "Dark" });
            theme.SelectedIndex = current.Dark ? 1 : 0;
            second.Items.AddRange(new object[] { "Hide", "Show" });
            second.SelectedIndex = current.compare ? 1 : 0;

            differences.Items.AddRange(new object[] { "Off", "On" });
            differences.SelectedIndex = current.highlight ? 1 : 0;

            var labels = new[] { "Default site for deck codes", "Appearance", "Second deck (compare)", "Highlight differences" };
            var choices = new[] { site, theme, second, differences };
            for (var i = 0; i < choices.Length; i++)
            {
                Controls.Add(new Label { Text = labels[i], Bounds = new Rectangle(px(12), px(16 + i * 34), px(180), px(22)) });
                choices[i].Bounds = new Rectangle(px(200), px(12 + i * 34), px(148), px(24));
                Controls.Add(choices[i]);
            }

            var save = new Button { Text = "Save", DialogResult = DialogResult.OK, Bounds = new Rectangle(px(170), px(156), px(85), px(28)) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(px(263), px(156), px(85), px(28)) };
            Controls.Add(save);
            Controls.Add(cancel);
            AcceptButton = save;
            CancelButton = cancel;

            var dark = current.Dark;
            Load += delegate { Theme.Apply(this, dark); };
        }

        public Settings Chosen
        {
            get
            {
                return new Settings {
                    site = Settings.SiteKeys[site.SelectedIndex], theme = theme.SelectedIndex == 1 ? "dark" : "light",
                    compare = second.SelectedIndex == 1, highlight = differences.SelectedIndex == 1 };
            }
        }
    }
}
