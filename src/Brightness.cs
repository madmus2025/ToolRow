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
    /// The screen brightness: one slider per screen, left to right as they stand, and the night light switch below.
    /// The values come from app.Displays, which talks to the monitors on its own thread.
    /// </summary>
    public class BrightnessView : FlyoutView
    {
        class Row
        {
            public MonitorInfo M;
            public Rectangle R, Icon, Text, Track, Value;
        }

        readonly Timer timer = new Timer { Interval = 1000 };
        List<Row> rows = new List<Row>();
        Rectangle settingsBtn, nightRow, nightSwitch;
        Row drag, hotRow;
        string hot;                         // "settings", "track", "night"
        bool loading = true;
        bool? night;
        /// <summary>Demo data for tools/Screenshots.cs: nothing is read or set.</summary>
        internal bool Demo;

        public BrightnessView(App app) : base(app)
        {
            timer.Tick += delegate { ReadNight(); };
        }

        internal override bool Dragging { get { return drag != null; } }

        int RowH { get { return app.S(58); } }
        int NightH { get { return app.S(56); } }
        int BottomPad { get { return app.S(6); } }
        int ListH { get { return Math.Max(rows.Count * RowH, app.S(44)); } }

        public override Size Measure()
        {
            return new Size(app.S(380), HeaderH + ListH + app.S(9) + NightH + BottomPad);
        }

        // ------------------------------------------------------------------ data

        public override void Reload()
        {
            if (Demo) return;
            ReadNight();
            if (app.Displays.Monitors != null) { loading = false; SetRows(app.Displays.Monitors); }
        }

        public override void Start()
        {
            if (Demo) return;
            timer.Start();
            // the monitors answer slowly: show what is known, read them again in the background
            app.Displays.Refresh(() =>
            {
                if (IsDisposed) return;
                loading = false;
                int before = rows.Count;
                SetRows(app.Displays.Monitors);
                if (rows.Count != before) Relayout(); else DoLayout();
                Invalidate();
            });
        }

        public override void Stop() { timer.Stop(); }

        void SetRows(List<MonitorInfo> list)
        {
            var next = new List<Row>();
            foreach (var m in list)
            {
                // while a slider is held, keep its value (the screen may not have caught up yet)
                if (drag != null && drag.M.Device == m.Device) { m.Brightness = drag.M.Brightness; drag.M = m; next.Add(drag); continue; }
                next.Add(new Row { M = m });
            }
            if (drag != null && !next.Contains(drag)) drag = null;
            if (hotRow != null && !next.Contains(hotRow)) hotRow = null;
            rows = next;
        }

        void ReadNight()
        {
            if (Demo) return;
            bool? n = NightLight.Read();
            if (n != night) { night = n; Invalidate(); }
        }

        internal void SetDemo(List<MonitorInfo> list, bool nightOn)
        {
            Demo = true; loading = false; night = nightOn;
            SetRows(list);
        }

        void SetBrightness(Row r, int v)
        {
            v = Math.Max(0, Math.Min(100, v));
            if (r.M.Brightness == v) return;
            if (Demo) r.M.Brightness = v; else app.Displays.Set(r.M, v);
            Invalidate();
        }

        void ToggleNight()
        {
            if (Demo) { night = !(night ?? false); Invalidate(); return; }
            if (night == null) { app.CloseFlyout(); NightLight.OpenSettings(app); return; }
            app.ToggleNightLight();
            ReadNight();
        }

        // ------------------------------------------------------------------ layout

        public override void DoLayout()
        {
            int w = Width;
            if (w <= 0) return;
            settingsBtn = new Rectangle(w - app.S(10) - app.S(34), app.S(7), app.S(34), app.S(34));
            for (int i = 0; i < rows.Count; i++) LayoutRow(rows[i], new Rectangle(app.S(6), HeaderH + i * RowH, w - app.S(12), RowH));
            int y = HeaderH + ListH + app.S(9);
            nightRow = new Rectangle(app.S(6), y, w - app.S(12), NightH);
            nightSwitch = new Rectangle(nightRow.Right - app.S(14) - app.S(40), nightRow.Y + (NightH - app.S(20)) / 2, app.S(40), app.S(20));
            Invalidate();
        }

        void LayoutRow(Row r, Rectangle R)
        {
            r.R = R;
            int icon = app.S(32);
            r.Icon = new Rectangle(R.X + app.S(10), R.Y + (R.Height - icon) / 2, icon, icon);
            int x0 = r.Icon.Right + app.S(14);
            int cy = R.Bottom - app.S(20);
            r.Value = new Rectangle(R.Right - app.S(8) - app.S(32), cy - app.S(10), app.S(32), app.S(20));
            int tx = x0 + app.S(10);
            r.Track = new Rectangle(tx, cy - app.S(12), Math.Max(app.S(20), r.Value.X - app.S(12) - tx), app.S(24));
            r.Text = new Rectangle(x0, R.Y + app.S(8), r.Value.Right - x0, app.S(20));
        }

        // ------------------------------------------------------------------ painting

        /// <summary>For tools/Screenshots.cs.</summary>
        internal Bitmap RenderFrame(bool glass, string hotPart, int hotIndex)
        {
            DoLayout();
            hot = hotPart; hotRow = hotIndex >= 0 && hotIndex < rows.Count ? rows[hotIndex] : null;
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
                g.DrawString(Tools.Brightness.Name, app.TitleFont, tb, new RectangleF(app.S(16), 0, settingsBtn.X - app.S(20), HeaderH), left);
                GlyphButton(g, th, settingsBtn, "\uE713", hot == "settings", glyphs, tb);

                if (loading && rows.Count == 0)
                    g.DrawString(L.T("Bildschirme werden gelesen …", "Reading the displays …"), app.UiFont, sb,
                        new RectangleF(app.S(16), HeaderH, Width - app.S(32), app.S(36)), left);
                foreach (var r in rows) DrawRow(g, th, r, glyphs, tb, sb, left);

                int lineY = HeaderH + ListH + app.S(4);
                using (var pen = new Pen(th.Border)) g.DrawLine(pen, app.S(16), lineY, Width - app.S(16), lineY);

                // night light
                bool on = night ?? false;
                if (hot == "night") Theme.FillRound(g, nightRow, th.Hover, app.S(5));
                var icon = new Rectangle(nightRow.X + app.S(10), nightRow.Y + (NightH - app.S(32)) / 2, app.S(32), app.S(32));
                Tile(g, th, icon, "\uE708", glyphs, on, on ? (Color?)Color.FromArgb(th.Dark ? 255 : 214, th.Dark ? 196 : 128, th.Dark ? 84 : 0) : null);
                int tx = icon.Right + app.S(14);
                if (night == null)
                {
                    g.DrawString(Tools.Night.Name, app.UiFont, tb, new RectangleF(tx, nightRow.Y + app.S(8), nightSwitch.X - tx, app.S(20)), left);
                    g.DrawString(L.T("In den Windows-Einstellungen einrichten …", "Set it up in the Windows settings …"), app.UiFont, sb,
                        new RectangleF(tx, nightRow.Y + app.S(28), nightRow.Right - tx - app.S(8), app.S(20)), left);
                }
                else
                {
                    g.DrawString(Tools.Night.Name, app.UiFont, tb, new RectangleF(tx, nightRow.Y, nightSwitch.X - tx - app.S(8), NightH), left);
                    using (var right = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                        g.DrawString(on ? L.T("An", "On") : L.T("Aus", "Off"), app.UiFont, sb,
                            new RectangleF(nightSwitch.X - app.S(60), nightRow.Y, app.S(50), NightH), right);
                    DrawSwitch(g, th, nightSwitch, on, hot == "night");
                }
            }
            using (var pen = new Pen(th.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        void DrawRow(Graphics g, Theme th, Row r, Font glyphs, Brush tb, Brush sb, StringFormat left)
        {
            bool can = r.M.Brightness >= 0;
            Tile(g, th, r.Icon, r.M.Builtin ? "\uE7F8" : "\uE7F4", glyphs, can);
            var tr = new RectangleF(r.Text.X, r.Text.Y, r.Text.Width, r.Text.Height);
            if (r.M.Detail == null) g.DrawString(r.M.Name, app.UiFont, can ? tb : sb, tr, left);
            else
            {
                float nameW = Math.Min(tr.Width * 0.6f, g.MeasureString(r.M.Name, app.UiFont).Width);
                g.DrawString(r.M.Name, app.UiFont, can ? tb : sb, new RectangleF(tr.X, tr.Y, nameW + app.S(2), tr.Height), left);
                g.DrawString("·  " + r.M.Detail, app.UiFont, sb, new RectangleF(tr.X + nameW + app.S(4), tr.Y, tr.Width - nameW - app.S(4), tr.Height), left);
            }
            if (!can)
            {
                g.DrawString(L.T("Nicht einstellbar (DDC/CI im Monitormenü aus?)", "Cannot be set (DDC/CI off in the monitor's menu?)"), app.SmallFont, sb,
                    new RectangleF(r.Text.X, r.Track.Y, r.R.Right - r.Text.X - app.S(8), r.Track.Height), left);
                return;
            }
            DrawSlider(g, th, r.Track, r.M.Brightness / 100f, 0, false, drag == r || (hotRow == r && hot == "track"));
            using (var right = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                g.DrawString(r.M.Brightness.ToString(), app.UiFont, tb, r.Value, right);
        }

        // ------------------------------------------------------------------ mouse and keys

        Row RowAt(Point p)
        {
            foreach (var r in rows) if (r.R.Contains(p)) return r;
            return null;
        }

        static bool OnTrack(Row r, Point p)
        {
            return p.Y >= r.Track.Y - 4 && p.Y <= r.Track.Bottom + 4 && p.X >= r.Track.X - 12 && p.X <= r.Track.Right + 12;
        }

        void HitTest(Point p, out Row row, out string part)
        {
            row = null; part = null;
            if (settingsBtn.Contains(p)) { part = "settings"; return; }
            if (nightRow.Contains(p)) { part = "night"; return; }
            row = RowAt(p);
            if (row != null && row.M.Brightness >= 0 && OnTrack(row, p)) part = "track";
        }

        int ValueAt(Row r, int x) { return (int)Math.Round((x - r.Track.X) * 100.0 / Math.Max(1, r.Track.Width)); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            Row row; string part;
            HitTest(e.Location, out row, out part);
            if (part == "track") { drag = row; Capture = true; SetBrightness(row, ValueAt(row, e.X)); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (drag != null) { SetBrightness(drag, ValueAt(drag, e.X)); return; }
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
            if (part == "settings") { app.CloseFlyout(); Tools.OpenDisplaySettings(app); }
            else if (part == "night") ToggleNight();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hot != null || hotRow != null) { hot = null; hotRow = null; Invalidate(); }
            UpdateHint();
        }

        int wheel;

        /// <summary>The wheel over a screen's row: 5 % per notch; elsewhere all screens together.</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            wheel += e.Delta;
            int notches = wheel / 120;
            if (notches == 0) return;
            wheel -= notches * 120;
            Row row = RowAt(e.Location);
            if (row != null) { if (row.M.Brightness >= 0) SetBrightness(row, Step(row.M.Brightness, notches)); return; }
            foreach (var r in rows) if (r.M.Brightness >= 0) SetBrightness(r, Step(r.M.Brightness, notches));
        }

        static int Step(int v, int notches) { return (int)Math.Round((v + notches * 5) / 5.0) * 5; }

        protected override bool IsInputKey(Keys k)
        {
            Keys key = k & Keys.KeyCode;
            return key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right || base.IsInputKey(k);
        }

        /// <summary>Arrow keys: all screens together, 5 % (with Shift 10 %); N switches the night light.</summary>
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            int d = e.Shift ? 2 : 1;
            switch (e.KeyCode)
            {
                case Keys.Up: case Keys.Right: break;
                case Keys.Down: case Keys.Left: d = -d; break;
                case Keys.N: ToggleNight(); e.Handled = true; return;
                default: return;
            }
            foreach (var r in rows) if (r.M.Brightness >= 0) SetBrightness(r, Step(r.M.Brightness, d));
            e.Handled = true;
        }

        void UpdateHint()
        {
            string text = hot == "settings" ? L.T("Anzeigeeinstellungen von Windows", "Windows display settings") : null;
            ShowHint(text, settingsBtn);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
