using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickDock
{
    public class DialogBase : Form
    {
        protected readonly App app;
        protected readonly TableLayoutPanel table;
        protected Button okButton, cancelButton;

        public DialogBase(App app, string title)
        {
            this.app = app;
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            TopMost = true;
            Font = new Font("Segoe UI", 9f);
            AutoScaleMode = AutoScaleMode.None;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            if (app.AppIcon != null) Icon = app.AppIcon;
            table = new TableLayoutPanel
            {
                ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(app.S(12)), Location = new Point(0, 0)
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            Controls.Add(table);
        }

        protected void Row(string label, Control c)
        {
            int r = table.RowCount;
            table.RowCount = r + 1;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (!string.IsNullOrEmpty(label))
                table.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, app.S(4), app.S(12), app.S(4)) }, 0, r);
            c.Margin = new Padding(0, app.S(4), 0, app.S(4));
            table.Controls.Add(c, 1, r);
        }

        protected void FullRow(Control c)
        {
            int r = table.RowCount;
            table.RowCount = r + 1;
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(c, 0, r);
            table.SetColumnSpan(c, 2);
        }

        protected void Buttons()
        {
            var fp = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, app.S(12), 0, 0) };
            cancelButton = new Button { Text = "Abbrechen", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(app.S(90), 0) };
            okButton = new Button { Text = "OK", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(app.S(90), 0) };
            fp.Controls.Add(cancelButton);
            fp.Controls.Add(okButton);
            FullRow(fp);
            AcceptButton = okButton;
            CancelButton = cancelButton;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.SetForegroundWindow(Handle);
            Activate();
        }
    }

    public class InputDialog : DialogBase
    {
        readonly TextBox tb;

        InputDialog(App app, string title, string prompt, string value) : base(app, title)
        {
            tb = new TextBox { Text = value ?? "", Width = app.S(340) };
            Row(prompt, tb);
            Buttons();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            tb.Focus();
            tb.SelectAll();
        }

        public static string Ask(App app, string title, string prompt, string value)
        {
            using (var d = new InputDialog(app, title, prompt, value))
                return d.ShowDialog() == DialogResult.OK ? d.tb.Text.Trim() : null;
        }
    }

    public class EditForm : DialogBase
    {
        readonly TextBox tbName, tbPath, tbArgs, tbDir;
        readonly CheckBox chkAdmin;
        readonly string originalFull;

        public EditForm(App app, DockItem it) : base(app, "Verknüpfung bearbeiten")
        {
            originalFull = app.FullPath(it);
            tbName = new TextBox { Text = it.Name ?? "", Width = app.S(380) };
            Row("Name:", tbName);

            tbPath = new TextBox { Text = originalFull ?? "", Width = app.S(340) };
            var browse = new Button { Text = "…", Width = app.S(34), Height = tbPath.Height + 2, Margin = new Padding(app.S(4), 0, 0, 0) };
            browse.Click += delegate
            {
                using (var d = new OpenFileDialog { DereferenceLinks = false, Title = "Ziel auswählen", Filter = "Alle Dateien|*.*" })
                    if (d.ShowDialog(this) == DialogResult.OK) tbPath.Text = d.FileName;
            };
            var fp = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            fp.Controls.Add(tbPath); fp.Controls.Add(browse);
            Row("Ziel:", fp);

            tbArgs = new TextBox { Text = it.Args ?? "", Width = app.S(380) };
            Row("Argumente:", tbArgs);
            tbDir = new TextBox { Text = it.WorkDir ?? "", Width = app.S(380) };
            Row("Ausführen in:", tbDir);
            chkAdmin = new CheckBox { Text = "Immer als Administrator ausführen", AutoSize = true, Checked = it.Admin };
            Row("", chkAdmin);

            if (originalFull != null && originalFull.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var props = new LinkLabel { Text = "Windows-Eigenschaften der Verknüpfung öffnen (Symbol, Ziel, Tastenkürzel …)", AutoSize = true };
                string p = originalFull;
                props.LinkClicked += delegate { Shell.ShowProperties(p); };
                Row("", props);
            }
            Buttons();
        }

        public void ApplyTo(DockItem it)
        {
            if (tbName.Text.Trim().Length > 0) it.Name = tbName.Text.Trim();
            string p = tbPath.Text.Trim();
            if (p.Length > 0 && !string.Equals(p, originalFull, StringComparison.OrdinalIgnoreCase)) it.Path = p;
            it.Args = tbArgs.Text.Trim().Length > 0 ? tbArgs.Text.Trim() : null;
            it.WorkDir = tbDir.Text.Trim().Length > 0 ? tbDir.Text.Trim() : null;
            it.Admin = chkAdmin.Checked;
        }
    }

    public class SettingsForm : DialogBase
    {
        static readonly string[] EdgeKeys = { "bottom", "top", "left", "right", "float" };
        static readonly string[] EdgeNames = { "Unten (über der Taskleiste)", "Oben", "Links", "Rechts", "Frei schwebend (verschiebbar)" };
        static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48 };
        static readonly string[] ThemeKeys = { "auto", "dark", "light" };
        static readonly string[] ThemeNames = { "Wie die Windows-Taskleiste", "Dunkel", "Hell" };

        readonly ComboBox cbEdge, cbScreen, cbSize, cbTheme, cbHotkey;
        readonly CheckBox chkGlass, chkApps, chkAutostart, chkLocked;
        readonly TextBox tbData;
        readonly Screen[] screens;
        public string NewDataDir;

        public SettingsForm(App app) : base(app, "QuickDock – Einstellungen")
        {
            var s = app.Settings;
            cbEdge = Combo(EdgeNames, Math.Max(0, Array.IndexOf(EdgeKeys, s.Edge)));
            Row("Position:", cbEdge);

            screens = Screen.AllScreens;
            var names = new string[screens.Length];
            int selScreen = 0;
            for (int i = 0; i < screens.Length; i++)
            {
                names[i] = "Bildschirm " + (i + 1) + (screens[i].Primary ? " (Hauptbildschirm)" : "") + " – " + screens[i].Bounds.Width + " × " + screens[i].Bounds.Height;
                if (screens[i].DeviceName == s.ScreenName || (string.IsNullOrEmpty(s.ScreenName) && screens[i].Primary)) selScreen = i;
            }
            cbScreen = Combo(names, selScreen);
            Row("Bildschirm:", cbScreen);

            var sizeNames = new string[Sizes.Length];
            for (int i = 0; i < Sizes.Length; i++) sizeNames[i] = Sizes[i] + " px" + (Sizes[i] == 16 ? " (wie die alte Symbolleiste)" : "");
            cbSize = Combo(sizeNames, Math.Max(0, Array.IndexOf(Sizes, s.IconSize)));
            Row("Symbolgröße:", cbSize);

            cbTheme = Combo(ThemeNames, Math.Max(0, Array.IndexOf(ThemeKeys, s.Theme)));
            Row("Farbschema:", cbTheme);
            chkGlass = new CheckBox { Text = "Glaseffekt (durchscheinend wie die Taskleiste)", AutoSize = true, Checked = s.Glass };
            Row("", chkGlass);

            cbHotkey = Combo(App.HotkeyNames, Math.Max(0, Array.IndexOf(App.HotkeyKeys, s.Hotkey ?? "")));
            Row("Such-Hotkey:", cbHotkey);
            chkApps = new CheckBox { Text = "Alle installierten Apps in der Suche anzeigen", AutoSize = true, Checked = s.SearchApps };
            Row("", chkApps);

            chkLocked = new CheckBox { Text = "Leiste sperren (kein versehentliches Verschieben)", AutoSize = true, Checked = s.Locked };
            Row("", chkLocked);
            chkAutostart = new CheckBox { Text = "Mit Windows starten", AutoSize = true, Checked = App.AutostartEnabled };
            Row("", chkAutostart);

            tbData = new TextBox { ReadOnly = true, Width = app.S(300), Text = app.Store.DataDir };
            var btn = new Button { Text = "Ändern …", AutoSize = true, Margin = new Padding(app.S(4), 0, 0, 0) };
            btn.Click += delegate
            {
                using (var d = new FolderBrowserDialog { Description = "Ordner für die Leiste wählen (z. B. ein Sync-Ordner)", SelectedPath = tbData.Text, ShowNewFolderButton = true })
                    if (d.ShowDialog(this) == DialogResult.OK) { NewDataDir = d.SelectedPath; tbData.Text = d.SelectedPath; }
            };
            var fp = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            fp.Controls.Add(tbData); fp.Controls.Add(btn);
            Row("Datenordner:", fp);
            var hint = new Label
            {
                AutoSize = true, MaximumSize = new Size(app.S(460), 0), ForeColor = SystemColors.GrayText,
                Text = "Tipp: Liegt der Datenordner in einem synchronisierten Ordner (GoodSync, OneDrive …), hast du auf allen PCs dieselbe Leiste. Position, Größe und Farben bleiben pro PC getrennt."
            };
            Row("", hint);
            Buttons();
        }

        ComboBox Combo(string[] items, int sel)
        {
            var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = app.S(340) };
            c.Items.AddRange(items);
            if (sel >= 0 && sel < items.Length) c.SelectedIndex = sel;
            return c;
        }

        public void ApplyTo(AppSettings s, out bool autostart)
        {
            s.Edge = EdgeKeys[Math.Max(0, cbEdge.SelectedIndex)];
            int si = cbScreen.SelectedIndex;
            s.ScreenName = si >= 0 && si < screens.Length && !screens[si].Primary ? screens[si].DeviceName : null;
            s.IconSize = Sizes[Math.Max(0, cbSize.SelectedIndex)];
            s.Theme = ThemeKeys[Math.Max(0, cbTheme.SelectedIndex)];
            s.Glass = chkGlass.Checked;
            s.Hotkey = App.HotkeyKeys[Math.Max(0, cbHotkey.SelectedIndex)];
            s.SearchApps = chkApps.Checked;
            s.Locked = chkLocked.Checked;
            autostart = chkAutostart.Checked;
        }
    }
}
