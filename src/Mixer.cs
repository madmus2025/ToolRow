using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace ToolRow
{
    /// <summary>
    /// The volume mixer: the output device on top, below it every program that plays sound.
    /// Each row has a slider (with the current level shown inside it), the value and a mute button.
    /// </summary>
    public class MixerView : FlyoutView
    {
        class Row
        {
            public AudioApp App;            // null: the output device
            public string Name;
            public string Detail;           // the folder that tells two copies of one program apart
            public float Volume, Level;     // Level: smoothed meter, 0..1 of the volume
            public bool Mute;
            public Rectangle R, Icon, Text, Track, Value, MuteBtn;
        }

        readonly Timer timer = new Timer { Interval = 40 };
        readonly Row master = new Row();
        List<Row> rows = new List<Row>();
        List<AudioDevice> devices = new List<AudioDevice>();
        Rectangle settingsBtn, classicBtn, deviceBtn, listClip;
        int scroll, contentH, tick;
        Row drag, hotRow;
        string hot;                         // "settings", "classic", "device", "track", "mute"
        bool deviceMissing;
        /// <summary>Demo data for tools/Screenshots.cs: no audio calls, nothing changes.</summary>
        internal bool Demo;

        public MixerView(App app) : base(app)
        {
            timer.Tick += delegate { OnTick(); };
        }

        internal override bool Dragging { get { return drag != null; } }
        Audio Audio { get { return app.Audio; } }

        int MasterH { get { return app.S(66); } }
        int HeadH { get { return app.S(36); } }
        int RowH { get { return app.S(58); } }
        int BottomPad { get { return app.S(10); } }

        public override Size Measure()
        {
            int list = Math.Max(rows.Count * RowH, app.S(44));
            return new Size(app.S(380), HeaderH + MasterH + HeadH + list + BottomPad);
        }

        public override void Start() { timer.Start(); }
        public override void Stop() { timer.Stop(); }

        // ------------------------------------------------------------------ data

        /// <summary>Reads the device, its volume and the programs again; keeps the meters of rows that stay.</summary>
        public override void Reload()
        {
            if (Demo) return;
            Audio.Poll();
            devices = Audio.Devices();
            deviceMissing = !Audio.HasDevice;
            master.Name = deviceMissing ? L.T("Kein Ausgabegerät gefunden", "No output device found") : Audio.DeviceName;
            master.Volume = Audio.Volume;
            master.Mute = Audio.Mute;
            var old = new Dictionary<string, Row>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows) old[r.App.Key] = r;
            var next = new List<Row>();
            foreach (var a in Audio.Apps())
            {
                Row r;
                if (!old.TryGetValue(a.Key, out r)) r = new Row();
                r.App = a;
                if (r != drag) { r.Volume = a.Volume; r.Mute = a.Mute; }
                next.Add(r);
            }
            Disambiguate(next);
            bool resize = next.Count != rows.Count;
            if (drag != null && drag != master && !next.Contains(drag)) drag = null;
            rows = next;
            if (resize) Relayout(); else DoLayout();
            Invalidate();
        }

        /// <summary>Two programs with the same name (two copies of one app): note the folder that tells them apart.</summary>
        static void Disambiguate(List<Row> list)
        {
            foreach (var r in list) { r.Name = r.App.Name; r.Detail = null; }
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    AudioApp a = list[i].App, b = list[j].App;
                    if (!string.Equals(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase) || a.ExePath == null || b.ExePath == null) continue;
                    string[] pa = a.ExePath.Split('\\'), pb = b.ExePath.Split('\\');
                    for (int k = 0; k < Math.Min(pa.Length, pb.Length) - 1; k++)
                    {
                        if (string.Equals(pa[k], pb[k], StringComparison.OrdinalIgnoreCase)) continue;
                        if (list[i].Detail == null) list[i].Detail = pa[k];
                        if (list[j].Detail == null) list[j].Detail = pb[k];
                        break;
                    }
                }
        }

        /// <summary>Sets demo content for the README screenshot.</summary>
        internal void SetDemo(string device, int formFactor, float volume, float level, List<KeyValuePair<AudioApp, float>> apps)
        {
            Demo = true;
            devices = new List<AudioDevice> { new AudioDevice { Id = "1", Name = device, FormFactor = formFactor }, new AudioDevice { Id = "2", Name = "x" } };
            demoFormFactor = formFactor;
            master.Name = device; master.Volume = volume; master.Level = level;
            rows = new List<Row>();
            foreach (var kv in apps) rows.Add(new Row { App = kv.Key, Name = kv.Key.Name, Volume = kv.Key.Volume, Mute = kv.Key.Mute, Level = kv.Value });
        }
        int demoFormFactor;

        void OnTick()
        {
            if (Demo || Audio == null) return;
            if (++tick % 25 == 0) Reload();     // about once a second: new programs, changes from elsewhere
            bool changed = false;
            changed |= Meter(master, deviceMissing ? 0 : Audio.Peak());
            foreach (var r in rows) changed |= Meter(r, Audio.Peak(r.App));
            if (changed) Invalidate();
        }

        /// <summary>Smooths the meter: jumps up at once, falls back gently.</summary>
        static bool Meter(Row r, float peak)
        {
            float target = r.Mute ? 0 : peak;
            float v = target >= r.Level ? target : Math.Max(target, r.Level - 0.035f);
            if (Math.Abs(v - r.Level) < 0.002f) return false;
            r.Level = v;
            return true;
        }

        void SetVolume(Row r, float v)
        {
            v = Math.Max(0, Math.Min(1, v));
            r.Volume = v;
            if (v > 0) r.Mute = false;
            if (!Demo)
            {
                if (r == master) Audio.SetVolume(v); else Audio.SetVolume(r.App, v);
                if (r == master) app.AudioChanged();
            }
            Invalidate();
        }

        void ToggleMute(Row r)
        {
            r.Mute = !r.Mute;
            if (!Demo)
            {
                if (r == master) { Audio.SetMute(r.Mute); app.AudioChanged(); }
                else Audio.SetMute(r.App, r.Mute);
            }
            Invalidate();
        }

        // ------------------------------------------------------------------ layout

        public override void DoLayout()
        {
            int w = Width;
            if (w <= 0) return;
            classicBtn = new Rectangle(w - app.S(10) - app.S(34), app.S(7), app.S(34), app.S(34));
            settingsBtn = new Rectangle(classicBtn.X - app.S(36), classicBtn.Y, classicBtn.Width, classicBtn.Height);
            LayoutRow(master, new Rectangle(app.S(6), HeaderH, w - app.S(12), MasterH));
            int y = HeaderH + MasterH + HeadH;
            listClip = new Rectangle(0, y, w, Math.Max(0, Height - y - BottomPad));
            contentH = rows.Count * RowH;
            scroll = Math.Max(0, Math.Min(scroll, contentH - listClip.Height));
            for (int i = 0; i < rows.Count; i++) LayoutRow(rows[i], new Rectangle(app.S(6), y + i * RowH - scroll, w - app.S(12), RowH));
            Size ts = TextRenderer.MeasureText(master.Name ?? "", app.UiFontBold);
            int dw = Math.Min(ts.Width + app.S(devices.Count > 1 ? 34 : 14), master.Text.Width + app.S(8));
            deviceBtn = new Rectangle(master.Text.X - app.S(7), master.Text.Y - app.S(4), dw, master.Text.Height + app.S(8));
            Invalidate();
        }

        void LayoutRow(Row r, Rectangle R)
        {
            r.R = R;
            int icon = app.S(32);
            r.Icon = new Rectangle(R.X + app.S(10), R.Y + (R.Height - icon) / 2, icon, icon);
            int x0 = r.Icon.Right + app.S(14);
            int cy = R.Bottom - app.S(r == master ? 22 : 20);
            r.MuteBtn = new Rectangle(R.Right - app.S(4) - app.S(34), cy - app.S(17), app.S(34), app.S(34));
            r.Value = new Rectangle(r.MuteBtn.X - app.S(36), cy - app.S(10), app.S(32), app.S(20));
            int tx = x0 + app.S(10);
            r.Track = new Rectangle(tx, cy - app.S(12), Math.Max(app.S(20), r.Value.X - app.S(10) - tx), app.S(24));
            r.Text = new Rectangle(x0, R.Y + app.S(r == master ? 9 : 8), r.Value.Right - x0, app.S(20));
        }

        // ------------------------------------------------------------------ painting

        /// <summary>Renders the mixer as it is on screen; tools/Screenshots.cs uses it with demo data.</summary>
        internal Bitmap RenderFrame(bool glass, string hotPart, int hotIndex)
        {
            DoLayout();
            hot = hotPart; hotRow = hotIndex < 0 ? master : rows[hotIndex];
            var bmp = RenderBitmap(glass);
            hot = null; hotRow = null;
            return bmp;
        }

        protected override void Render(Graphics g, bool glass)
        {
            Theme th = app.Theme;
            g.Clear(glass ? Color.FromArgb(0, 0, 0, 0) : th.PopupBg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = glass ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.ClearTypeGridFit;
            using (var tb = new SolidBrush(th.Text))
            using (var sb = new SolidBrush(th.SubText))
            using (var left = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            using (var glyphs = GlyphFont(16))
            {
                // header: title and the two Windows tools
                g.DrawString(Tools.MixerName, app.TitleFont, tb, new RectangleF(app.S(16), 0, settingsBtn.X - app.S(20), HeaderH), left);
                GlyphButton(g, th, settingsBtn, "\uE713", hot == "settings", glyphs, tb);
                GlyphButton(g, th, classicBtn, "\uE9E9", hot == "classic", glyphs, tb);

                // the output device
                if (hot == "device" && !deviceMissing) Theme.FillRound(g, deviceBtn, th.Hover, app.S(4));
                DrawRow(g, th, master, glyphs, tb, sb, left);

                int lineY = HeaderH + MasterH + app.S(4);
                using (var pen = new Pen(th.Border)) g.DrawLine(pen, app.S(16), lineY, Width - app.S(16), lineY);
                g.DrawString("Apps", app.UiFontBold, sb, new RectangleF(app.S(16), lineY + app.S(4), Width - app.S(32), HeadH - app.S(6)), left);

                // the programs
                var clip = g.Clip;
                g.SetClip(listClip);
                foreach (var r in rows)
                    if (r.R.Bottom > listClip.Top && r.R.Top < listClip.Bottom) DrawRow(g, th, r, glyphs, tb, sb, left);
                if (rows.Count == 0)
                    g.DrawString(L.T("Gerade spielt kein Programm Ton ab.", "No program is playing sound right now."), app.UiFont, sb,
                        new RectangleF(app.S(16), listClip.Y, Width - app.S(32), app.S(36)), left);
                if (contentH > listClip.Height && listClip.Height > 0)
                {
                    int bar = Math.Max(app.S(24), listClip.Height * listClip.Height / contentH);
                    int top = listClip.Y + (listClip.Height - bar) * scroll / Math.Max(1, contentH - listClip.Height);
                    Theme.FillRound(g, new Rectangle(Width - app.S(5), top, app.S(3), bar), Color.FromArgb(110, th.SubText), app.S(2));
                }
                g.Clip = clip;
            }
            using (var pen = new Pen(th.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        void DrawRow(Graphics g, Theme th, Row r, Font glyphs, Brush tb, Brush sb, StringFormat left)
        {
            bool isMaster = r == master;
            // icon: the device as a tile, the system sounds as a tile, programs with their own icon
            if (isMaster) Tile(g, th, r.Icon, Tools.DeviceGlyph(Demo ? demoFormFactor : Audio.DeviceFormFactor), glyphs, true);
            else if (r.App.System) Tile(g, th, r.Icon, "\uE7F3", glyphs, false);
            else
            {
                Bitmap bmp = r.App.ExePath != null ? IconCache.Get(r.App.ExePath, r.Icon.Width) : null;
                if (bmp != null) ItemPanel.DrawBitmap(g, bmp, r.Icon);
                else ItemPanel.DrawPlaceholder(g, th, r.Name, r.Icon);
            }

            // name (the device name opens the device list)
            var tr = new RectangleF(r.Text.X, r.Text.Y, r.Text.Width, r.Text.Height);
            if (isMaster)
            {
                float nameW = Math.Min(tr.Width - app.S(24), g.MeasureString(r.Name ?? "", app.UiFontBold).Width);
                g.DrawString(r.Name ?? "", app.UiFontBold, deviceMissing ? sb : tb, new RectangleF(tr.X, tr.Y, nameW + app.S(4), tr.Height), left);
                if (devices.Count > 1)
                    using (var small = GlyphFont(10))
                    using (var c = new StringFormat { LineAlignment = StringAlignment.Center })
                        g.DrawString("\uE70D", small, sb, new RectangleF(tr.X + nameW + app.S(6), tr.Y + app.S(1), app.S(16), tr.Height), c);
                if (deviceMissing) return;
            }
            else if (r.Detail == null) g.DrawString(r.Name ?? "", app.UiFont, r.Mute ? sb : tb, tr, left);
            else
            {
                // name, then the folder in grey; a long folder name loses its middle, so its distinguishing end stays
                float nameW = Math.Min(tr.Width * 0.6f, g.MeasureString(r.Name, app.UiFont).Width);
                g.DrawString(r.Name, app.UiFont, r.Mute ? sb : tb, new RectangleF(tr.X, tr.Y, nameW + app.S(2), tr.Height), left);
                using (var mid = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisPath })
                    g.DrawString("·  " + r.Detail, app.UiFont, sb, new RectangleF(tr.X + nameW + app.S(4), tr.Y, tr.Width - nameW - app.S(4), tr.Height), mid);
            }

            bool hotTrack = drag == r || (hotRow == r && hot == "track");
            DrawSlider(g, th, r.Track, r.Volume, r.Level, r.Mute, hotTrack);
            using (var right = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                g.DrawString(((int)Math.Round(r.Volume * 100)).ToString(), app.UiFont, r.Mute ? sb : tb, r.Value, right);
            GlyphButton(g, th, r.MuteBtn, Tools.VolumeGlyph(r.Volume, r.Mute), hotRow == r && hot == "mute", glyphs, r.Mute ? sb : tb);
        }

        // ------------------------------------------------------------------ mouse and keys

        Row RowAt(Point p)
        {
            if (master.R.Contains(p)) return master;
            if (!listClip.Contains(p)) return null;
            foreach (var r in rows) if (r.R.Contains(p)) return r;
            return null;
        }

        /// <summary>The slider takes clicks across its whole row height around the line, not just on the thin line.</summary>
        static bool OnTrack(Row r, Point p)
        {
            return p.Y >= r.Track.Y - 4 && p.Y <= r.Track.Bottom + 4 && p.X >= r.Track.X - 12 && p.X <= r.Track.Right + 12;
        }

        void HitTest(Point p, out Row row, out string part)
        {
            row = null; part = null;
            if (settingsBtn.Contains(p)) { part = "settings"; return; }
            if (classicBtn.Contains(p)) { part = "classic"; return; }
            if (deviceBtn.Contains(p) && !deviceMissing) { part = "device"; row = master; return; }
            row = RowAt(p);
            if (row == null || (row == master && deviceMissing)) { row = null; return; }
            if (row.MuteBtn.Contains(p)) part = "mute";
            else if (OnTrack(row, p)) part = "track";
        }

        float ValueAt(Row r, int x) { return (x - r.Track.X) / (float)Math.Max(1, r.Track.Width); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            Row row; string part;
            HitTest(e.Location, out row, out part);
            if (part == "track") { drag = row; Capture = true; SetVolume(row, ValueAt(row, e.X)); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag != null) { SetVolume(drag, ValueAt(drag, e.X)); return; }
            Row row; string part;
            HitTest(e.Location, out row, out part);
            if (row != hotRow || part != hot) { hotRow = row; hot = part; Invalidate(); UpdateHint(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (drag != null) { drag = null; Capture = false; Invalidate(); return; }
            if (e.Button != MouseButtons.Left) return;
            Row row; string part;
            HitTest(e.Location, out row, out part);
            switch (part)
            {
                case "mute": ToggleMute(row); break;
                case "device": ShowDeviceMenu(); break;
                case "settings": app.CloseFlyout(); Tools.OpenSoundSettings(app); break;
                case "classic": app.CloseFlyout(); Tools.OpenClassicMixer(app); break;
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hot != null || hotRow != null) { hot = null; hotRow = null; Invalidate(); }
            UpdateHint();
        }

        int wheel;

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            // a touchpad sends small steps: one notch of a mouse wheel (120) is 2 %
            wheel += e.Delta;
            int notches = wheel / 120;
            if (notches == 0) return;
            wheel -= notches * 120;
            Row row = RowAt(e.Location);
            bool scrollable = contentH > listClip.Height;
            // over the icon column of a long list the wheel scrolls; elsewhere on a row it changes the volume
            if (row != null && !(scrollable && row != master && e.X < row.Icon.Right + app.S(8)))
            {
                if (row == master && deviceMissing) return;
                SetVolume(row, (float)Math.Round(row.Volume * 50 + notches) / 50f);
                return;
            }
            if (scrollable) { scroll -= notches * RowH; DoLayout(); }
        }

        protected override bool IsInputKey(Keys k)
        {
            Keys key = k & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right || base.IsInputKey(k);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (deviceMissing) return;
            float step = e.Shift ? 0.1f : 0.02f;
            switch (e.KeyCode)
            {
                case Keys.Up: case Keys.Right: SetVolume(master, (float)Math.Round((master.Volume + step) * 50) / 50f); break;
                case Keys.Down: case Keys.Left: SetVolume(master, (float)Math.Round((master.Volume - step) * 50) / 50f); break;
                case Keys.M: ToggleMute(master); break;
                default: return;
            }
            e.Handled = true;
        }

        void UpdateHint()
        {
            string text = hot == "settings" ? L.T("Soundeinstellungen von Windows", "Windows sound settings")
                : hot == "classic" ? L.T("Lautstärkemixer von Windows", "Windows volume mixer")
                : hot == "mute" ? (hotRow.Mute ? L.T("Ton an", "Unmute") : L.T("Stumm", "Mute"))
                : hot == "device" && devices.Count > 1 ? L.T("Ausgabegerät wechseln", "Switch output device")
                : null;
            Rectangle r = hot == "settings" ? settingsBtn : hot == "classic" ? classicBtn : hot == "device" ? deviceBtn : hotRow != null ? hotRow.MuteBtn : Rectangle.Empty;
            ShowHint(text, r);
        }

        void ShowDeviceMenu()
        {
            if (Demo || devices.Count == 0) return;
            HideHint();
            var m = app.NewMenu();
            foreach (var d in devices)
            {
                var dev = d;
                var mi = App.MI(d.Name, () =>
                {
                    if (dev.Id == Audio.DeviceId) return;
                    if (!Audio.SetDefaultDevice(dev.Id))
                        app.Notify(L.T("Das Ausgabegerät konnte nicht gewechselt werden.", "The output device could not be switched."), ToolTipIcon.Warning);
                    app.AudioChanged();
                    Reload();
                    Relayout();
                });
                mi.Checked = d.Id == Audio.DeviceId;
                m.Items.Add(mi);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(App.MI(L.T("Soundeinstellungen …", "Sound settings …"), () => { app.CloseFlyout(); Tools.OpenSoundSettings(app); }));
            m.Closed += delegate { app.Post(m.Dispose); };
            m.Show(this, new Point(deviceBtn.X, deviceBtn.Bottom + app.S(2)));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
