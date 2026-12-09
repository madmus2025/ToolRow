using System;
using System.Drawing;
using System.Windows.Forms;

namespace ToolRow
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
            cancelButton = new Button { Text = L.T("Abbrechen", "Cancel"), DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(app.S(90), 0) };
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

        public EditForm(App app, DockItem it) : base(app, L.T("Verknüpfung bearbeiten", "Edit shortcut"))
        {
            originalFull = app.FullPath(it);
            tbName = new TextBox { Text = it.Name ?? "", Width = app.S(380) };
            Row("Name:", tbName);

            tbPath = new TextBox { Text = originalFull ?? "", Width = app.S(340) };
            var browse = new Button { Text = "…", Width = app.S(34), Height = tbPath.Height + 2, Margin = new Padding(app.S(4), 0, 0, 0) };
            browse.Click += delegate
            {
                using (var d = new OpenFileDialog { DereferenceLinks = false, Title = L.T("Ziel auswählen", "Choose target"), Filter = L.T("Alle Dateien", "All files") + "|*.*" })
                    if (d.ShowDialog(this) == DialogResult.OK) tbPath.Text = d.FileName;
            };
            var fp = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            fp.Controls.Add(tbPath); fp.Controls.Add(browse);
            Row(L.T("Ziel:", "Target:"), fp);

            tbArgs = new TextBox { Text = it.Args ?? "", Width = app.S(380) };
            Row(L.T("Argumente:", "Arguments:"), tbArgs);
            tbDir = new TextBox { Text = it.WorkDir ?? "", Width = app.S(380) };
            Row(L.T("Ausführen in:", "Start in:"), tbDir);
            chkAdmin = new CheckBox { Text = L.T("Immer als Administrator ausführen", "Always run as administrator"), AutoSize = true, Checked = it.Admin };
            Row("", chkAdmin);

            if (originalFull != null && originalFull.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var props = new LinkLabel
                {
                    Text = L.T("Windows-Eigenschaften der Verknüpfung öffnen (Symbol, Ziel, Tastenkürzel …)",
                               "Open the Windows properties of the shortcut (icon, target, shortcut key …)"),
                    AutoSize = true
                };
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
        static string[] EdgeNames
        {
            get
            {
                return L.En
                    ? new[] { "Bottom (above the taskbar)", "Top", "Left", "Right", "Floating (movable)" }
                    : new[] { "Unten (über der Taskleiste)", "Oben", "Links", "Rechts", "Frei schwebend (verschiebbar)" };
            }
        }
        static readonly string[] AlignKeys = { "start", "center", "end" };
        static string[] AlignNames(bool vertical)
        {
            if (vertical) return L.En ? new[] { "Top", "Middle", "Bottom" } : new[] { "Oben", "Mitte", "Unten" };
            return L.En ? new[] { "Left", "Center", "Right" } : new[] { "Links", "Mitte", "Rechts" };
        }
        static bool IsVertical(int edgeIndex) { return edgeIndex == 2 || edgeIndex == 3; }
        static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48 };
        static readonly string[] ThemeKeys = { "auto", "dark", "light" };
        static string[] ThemeNames
        {
            get { return L.En ? new[] { "Like the Windows taskbar", "Dark", "Light" } : new[] { "Wie die Windows-Taskleiste", "Dunkel", "Hell" }; }
        }

        readonly ComboBox cbLang, cbEdge, cbAlign, cbScreen, cbSize, cbTheme, cbHotkey;
        readonly CheckBox chkGlass, chkApps, chkAutostart, chkLocked, chkUpdates;
        readonly Label lblUpdate;
        readonly LinkLabel lnkPage, lnkCheck;
        readonly TextBox tbData;
        readonly Screen[] screens;
        public string NewDataDir;

        public SettingsForm(App app) : base(app, L.T("ToolRow – Einstellungen", "ToolRow – Settings"))
        {
            var s = app.Settings;
            // always bilingual, so it can be found whatever language is set
            cbLang = Combo(L.Names, Math.Max(0, Array.IndexOf(L.Keys, s.Language ?? "auto")));
            Row("Sprache / Language:", cbLang);

            cbEdge = Combo(EdgeNames, Math.Max(0, Array.IndexOf(EdgeKeys, s.Edge)));
            Row("Position:", cbEdge);

            // the words follow the position: left/center/right along a horizontal bar, top/middle/bottom along a vertical one
            cbAlign = Combo(AlignNames(IsVertical(cbEdge.SelectedIndex)), Math.Max(0, Array.IndexOf(AlignKeys, s.Align ?? "start")));
            Row(L.T("Icons ausrichten:", "Icon alignment:"), cbAlign);
            cbEdge.SelectedIndexChanged += delegate
            {
                int keep = cbAlign.SelectedIndex;
                cbAlign.Items.Clear();
                cbAlign.Items.AddRange(AlignNames(IsVertical(cbEdge.SelectedIndex)));
                cbAlign.SelectedIndex = Math.Max(0, keep);
            };

            screens = Screen.AllScreens;
            var names = new string[screens.Length];
            int selScreen = 0;
            for (int i = 0; i < screens.Length; i++)
            {
                names[i] = L.T("Bildschirm ", "Screen ") + (i + 1) + (screens[i].Primary ? L.T(" (Hauptbildschirm)", " (main screen)") : "")
                         + " – " + screens[i].Bounds.Width + " × " + screens[i].Bounds.Height;
                if (screens[i].DeviceName == s.ScreenName || (string.IsNullOrEmpty(s.ScreenName) && screens[i].Primary)) selScreen = i;
            }
            cbScreen = Combo(names, selScreen);
            Row(L.T("Bildschirm:", "Screen:"), cbScreen);

            var sizeNames = new string[Sizes.Length];
            for (int i = 0; i < Sizes.Length; i++)
                sizeNames[i] = Sizes[i] + " px";
            cbSize = Combo(sizeNames, Math.Max(0, Array.IndexOf(Sizes, s.IconSize)));
            Row(L.T("Symbolgröße:", "Icon size:"), cbSize);

            cbTheme = Combo(ThemeNames, Math.Max(0, Array.IndexOf(ThemeKeys, s.Theme)));
            Row(L.T("Farbschema:", "Color scheme:"), cbTheme);
            chkGlass = new CheckBox { Text = L.T("Glaseffekt (durchscheinend wie die Taskleiste)", "Glass effect (translucent like the taskbar)"), AutoSize = true, Checked = s.Glass };
            Row("", chkGlass);

            cbHotkey = Combo(App.HotkeyNames, Math.Max(0, Array.IndexOf(App.HotkeyKeys, s.Hotkey ?? "")));
            Row(L.T("Such-Hotkey:", "Search hotkey:"), cbHotkey);
            chkApps = new CheckBox { Text = L.T("Alle installierten Apps in der Suche anzeigen", "Show all installed apps in the search"), AutoSize = true, Checked = s.SearchApps };
            Row("", chkApps);

            chkLocked = new CheckBox { Text = L.T("Leiste sperren (kein versehentliches Verschieben)", "Lock the bar (no accidental moving)"), AutoSize = true, Checked = s.Locked };
            Row("", chkLocked);
            chkAutostart = new CheckBox { Text = L.T("Mit Windows starten", "Start with Windows"), AutoSize = true, Checked = App.AutostartEnabled };
            Row("", chkAutostart);
            chkUpdates = new CheckBox { Text = L.T("Einmal am Tag nach einer neuen Version suchen (bei GitHub)", "Check for a new version once a day (on GitHub)"), AutoSize = true, Checked = s.UpdateCheck };
            Row("", chkUpdates);

            tbData = new TextBox { ReadOnly = true, Width = app.S(300), Text = app.Store.DataDir };
            var btn = new Button { Text = L.T("Ändern …", "Change …"), AutoSize = true, Margin = new Padding(app.S(4), 0, 0, 0) };
            btn.Click += delegate
            {
                using (var d = new FolderBrowserDialog
                {
                    Description = L.T("Ordner für die Leiste wählen (z. B. ein Sync-Ordner)", "Choose a folder for the bar (e.g. a synced folder)"),
                    SelectedPath = tbData.Text, ShowNewFolderButton = true
                })
                    if (d.ShowDialog(this) == DialogResult.OK) { NewDataDir = d.SelectedPath; tbData.Text = d.SelectedPath; }
            };
            var fp = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            fp.Controls.Add(tbData); fp.Controls.Add(btn);
            Row(L.T("Datenordner:", "Data folder:"), fp);
            var hint = new Label
            {
                AutoSize = true, MaximumSize = new Size(app.S(460), 0), ForeColor = SystemColors.GrayText,
                Text = L.T("Tipp: Liegt der Datenordner in einem synchronisierten Ordner (OneDrive, Dropbox …), hast du auf allen PCs dieselbe Leiste. Position, Größe und Farben bleiben pro PC getrennt.",
                           "Tip: put the data folder in a synced folder (OneDrive, Dropbox …) and every PC gets the same bar. Position, size and colors stay separate per PC.")
            };
            Row("", hint);

            // the version, the way to the downloads and, if one is known, the newer version
            var ver = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var gap = new Padding(0, app.S(2), app.S(10), 0);
            ver.Controls.Add(new Label { Text = Updates.CurrentText, AutoSize = true, Margin = gap });
            lblUpdate = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = gap };
            lnkPage = new LinkLabel { AutoSize = true, Margin = gap };
            lnkPage.LinkClicked += delegate { app.OpenReleasesPage(); };
            lnkCheck = new LinkLabel { Text = L.T("Jetzt prüfen", "Check now"), AutoSize = true, Margin = gap };
            lnkCheck.LinkClicked += delegate
            {
                lnkCheck.Enabled = false;
                lblUpdate.Text = L.T("wird geprüft …", "checking …");
                app.CheckForUpdates(true);
            };
            ver.Controls.Add(lblUpdate); ver.Controls.Add(lnkPage); ver.Controls.Add(lnkCheck);
            Row("Version:", ver);
            ShowUpdateState(null, false);
            app.UpdateChecked += OnUpdateChecked;
            Buttons();
        }

        void OnUpdateChecked(string tag)
        {
            if (IsDisposed) return;
            lnkCheck.Enabled = true;
            ShowUpdateState(tag, true);
        }

        /// <summary>"current", "GitHub not reachable" or the newer version as a link to the download page.</summary>
        void ShowUpdateState(string tag, bool checkedNow)
        {
            string newer = app.NewerVersion;
            lnkPage.Text = newer != null ? L.T("Version " + newer + " herunterladen", "Download version " + newer)
                                         : L.T("Downloads und Neuigkeiten auf GitHub", "Downloads and news on GitHub");
            lnkPage.Font = newer != null ? new Font(Font, FontStyle.Bold) : Font;
            lblUpdate.Text = !checkedNow ? "" : tag == null ? L.T("GitHub nicht erreichbar", "GitHub not reachable")
                           : newer != null ? L.T("neue Version da", "new version out") : L.T("aktuell", "up to date");
            lblUpdate.Visible = lblUpdate.Text.Length > 0;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            app.UpdateChecked -= OnUpdateChecked;
            base.OnFormClosed(e);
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
            s.Language = L.Keys[Math.Max(0, cbLang.SelectedIndex)];
            s.Edge = EdgeKeys[Math.Max(0, cbEdge.SelectedIndex)];
            s.Align = AlignKeys[Math.Max(0, cbAlign.SelectedIndex)];
            int si = cbScreen.SelectedIndex;
            s.ScreenName = si >= 0 && si < screens.Length && !screens[si].Primary ? screens[si].DeviceName : null;
            s.IconSize = Sizes[Math.Max(0, cbSize.SelectedIndex)];
            s.Theme = ThemeKeys[Math.Max(0, cbTheme.SelectedIndex)];
            s.Glass = chkGlass.Checked;
            s.Hotkey = App.HotkeyKeys[Math.Max(0, cbHotkey.SelectedIndex)];
            s.SearchApps = chkApps.Checked;
            s.Locked = chkLocked.Checked;
            s.UpdateCheck = chkUpdates.Checked;
            autostart = chkAutostart.Checked;
        }
    }
}
