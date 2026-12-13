using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ToolRow
{
    /// <summary>
    /// The monitor input: per screen, left to right, its inputs; a click switches the monitor (DDC/CI, VCP 0x60).
    /// A right-click renames or hides an input or a whole screen; the eye in the header shows what is hidden.
    /// </summary>
    public class InputView : FlyoutView
    {
        class Row
        {
            public InputScreen S;
            public MonitorInputSettings E;
            public InputSetting I;          // null: the screen's own row
            public bool Note;               // "cannot be switched"
            public Rectangle R;
        }

        List<Row> rows = new List<Row>();
        Rectangle eyeBtn;
        Row hotRow;
        string hot;                         // "eye", "row"
        bool loading = true, showHidden;

        public InputView(App app) : base(app) { }

        int ScreenH { get { return app.S(46); } }
        int InputH { get { return app.S(36); } }
        int NoteH { get { return app.S(30); } }
        int Gap { get { return app.S(6); } }

        int ListH
        {
            get
            {
                if (rows.Count == 0) return app.S(44);
                int h = 0;
                foreach (var r in rows) h += HeightOf(r);
                return h;
            }
        }

        int HeightOf(Row r) { return r.Note ? NoteH : r.I == null ? ScreenH : InputH; }

        public override Size Measure()
        {
            return new Size(app.S(340), HeaderH + ListH + app.S(10));
        }

        // ------------------------------------------------------------------ data

        public override void Reload()
        {
            if (app.InputScreens != null) { loading = false; Build(); }
            if (Host != null && Host.IsHandleCreated) Relayout();
        }

        public override void Start()
        {
            // the monitors answer slowly: show what is known, read them again in the background
            app.RefreshInputs(() =>
            {
                if (IsDisposed) return;
                loading = false;
                Build();
                Relayout();
            });
        }

        void Build()
        {
            var next = new List<Row>();
            foreach (var s in app.InputScreens ?? new List<InputScreen>())
            {
                if (s.Builtin) continue;            // a laptop's own screen has no other input
                var e = app.InputSettings(s.Key, false);
                bool hiddenScreen = e != null && e.Hidden;
                if (hiddenScreen && !showHidden) continue;
                next.Add(new Row { S = s, E = e });
                if (!s.Ddc || e == null) { next.Add(new Row { S = s, E = e, Note = true }); continue; }
                if (hiddenScreen) continue;
                foreach (var i in e.Inputs)
                    if (!i.Hidden || showHidden) next.Add(new Row { S = s, E = e, I = i });
            }
            hotRow = null;
            rows = next;
        }

        void Changed()
        {
            app.SaveSettings();
            Build();
            Relayout();
        }

        // ------------------------------------------------------------------ layout

        public override void DoLayout()
        {
            int w = Width;
            if (w <= 0) return;
            eyeBtn = new Rectangle(w - app.S(10) - app.S(34), app.S(7), app.S(34), app.S(34));
            int y = HeaderH;
            foreach (var r in rows)
            {
                int h = HeightOf(r);
                r.R = new Rectangle(app.S(6), y, w - app.S(12), h);
                y += h;
            }
            Invalidate();
        }

        // ------------------------------------------------------------------ painting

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
                g.DrawString(Tools.Input.Name, app.TitleFont, tb, new RectangleF(app.S(16), 0, eyeBtn.X - app.S(20), HeaderH), left);
                if (showHidden) Theme.FillRound(g, eyeBtn, Color.FromArgb(th.Dark ? 80 : 48, th.Accent), app.S(4));
                using (var ab = new SolidBrush(th.AccentText)) GlyphButton(g, th, eyeBtn, "", hot == "eye", glyphs, showHidden ? ab : tb);

                if (rows.Count == 0)
                    g.DrawString(loading ? L.T("Bildschirme werden gelesen …", "Reading the displays …") : L.T("Kein Bildschirm zum Umschalten.", "No screen to switch."),
                        app.UiFont, sb, new RectangleF(app.S(16), HeaderH, Width - app.S(32), app.S(36)), left);

                bool firstScreen = true;
                foreach (var r in rows)
                {
                    if (r.I == null && !r.Note)
                    {
                        if (!firstScreen)
                            using (var pen = new Pen(th.Border)) g.DrawLine(pen, app.S(16), r.R.Y, Width - app.S(16), r.R.Y);
                        firstScreen = false;
                        DrawScreen(g, th, r, glyphs, tb, sb, left);
                    }
                    else if (r.Note)
                        g.DrawString(L.T("Nicht umschaltbar (DDC/CI im Monitormenü aus?)", "Cannot be switched (DDC/CI off in the monitor's menu?)"), app.SmallFont, sb,
                            new RectangleF(r.R.X + app.S(52), r.R.Y, r.R.Width - app.S(56), r.R.Height), left);
                    else DrawInput(g, th, r, tb, sb, left);
                }
            }
            using (var pen = new Pen(th.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        void DrawScreen(Graphics g, Theme th, Row r, Font glyphs, Brush tb, Brush sb, StringFormat left)
        {
            bool hidden = r.E != null && r.E.Hidden;
            var icon = new Rectangle(r.R.X + app.S(10), r.R.Y + (r.R.Height - app.S(32)) / 2 + app.S(2), app.S(32), app.S(32));
            Tile(g, th, icon, "", glyphs, r.S.Ddc && !hidden);
            int tx = icon.Right + app.S(10);
            var tr = new RectangleF(tx, r.R.Y + app.S(2), r.R.Right - tx - app.S(8), r.R.Height);
            string detail = r.S.Detail;
            if (hidden) detail = detail == null ? L.T("ausgeblendet", "hidden") : detail + ", " + L.T("ausgeblendet", "hidden");
            if (detail == null) { g.DrawString(r.S.Name, app.UiFontBold, hidden ? sb : tb, tr, left); return; }
            float nameW = Math.Min(tr.Width * 0.6f, g.MeasureString(r.S.Name, app.UiFontBold).Width);
            g.DrawString(r.S.Name, app.UiFontBold, hidden ? sb : tb, new RectangleF(tr.X, tr.Y, nameW + app.S(2), tr.Height), left);
            g.DrawString("·  " + detail, app.UiFont, sb, new RectangleF(tr.X + nameW + app.S(4), tr.Y, tr.Width - nameW - app.S(4), tr.Height), left);
        }

        void DrawInput(Graphics g, Theme th, Row r, Brush tb, Brush sb, StringFormat left)
        {
            bool cur = r.S.Current == r.I.Value;
            if (hotRow == r && hot == "row") Theme.FillRound(g, r.R, th.Hover, app.S(5));
            // a radio button: which input the monitor shows
            float d = app.S(16), cx = r.R.X + app.S(26), cy = r.R.Y + r.R.Height / 2f;
            var ring = new RectangleF(cx - d / 2, cy - d / 2, d, d);
            if (cur)
            {
                using (var b = new SolidBrush(th.AccentText)) g.FillEllipse(b, ring);
                float dot = app.S(6);
                using (var b = new SolidBrush(th.Dark ? Color.Black : Color.White)) g.FillEllipse(b, cx - dot / 2, cy - dot / 2, dot, dot);
            }
            else using (var pen = new Pen(th.SubText, Math.Max(1f, app.S(1)))) g.DrawEllipse(pen, ring);

            int tx = r.R.X + app.S(52);
            string name = InputNames.Of(r.I);
            var rest = new RectangleF(tx, r.R.Y, r.R.Right - tx - app.S(10), r.R.Height);
            g.DrawString(name, cur ? app.UiFontBold : app.UiFont, r.I.Hidden ? sb : tb, rest, left);
            using (var right = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                g.DrawString(r.I.Hidden ? L.T("ausgeblendet", "hidden") : InputNames.Hex(r.I.Value), app.SmallFont, sb, rest, right);
        }

        // ------------------------------------------------------------------ mouse

        Row RowAt(Point p)
        {
            foreach (var r in rows) if (r.R.Contains(p)) return r;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Row row = null; string part = null;
            if (eyeBtn.Contains(e.Location)) part = "eye";
            else { row = RowAt(e.Location); if (row != null && row.I != null) part = "row"; }
            if (row != hotRow || part != hot) { hotRow = row; hot = part; Invalidate(); UpdateHint(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hot != null || hotRow != null) { hot = null; hotRow = null; Invalidate(); }
            UpdateHint();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
            {
                if (eyeBtn.Contains(e.Location)) { showHidden = !showHidden; Build(); Relayout(); return; }
                var r = RowAt(e.Location);
                if (r != null && r.I != null && r.S.Current != r.I.Value) { app.SwitchInput(r.S, r.I.Value); Invalidate(); }
            }
            else if (e.Button == MouseButtons.Right)
            {
                var r = RowAt(e.Location);
                if (r != null && r.S.Ddc) ShowMenu(r, e.Location);
            }
        }

        void ShowMenu(Row r, Point at)
        {
            HideHint();
            var m = app.NewMenu();
            var e = app.InputSettings(r.S.Key, true);
            if (r.I != null)
            {
                var input = r.I;
                m.Items.Add(App.MI(L.T("Umbenennen …", "Rename …"), () => Ask(L.T("Umbenennen", "Rename"), "Name:", InputNames.Of(input), s =>
                {
                    input.Name = s == InputNames.Std(input.Value) ? null : s;
                })));
                m.Items.Add(App.MI(input.Hidden ? L.T("Einblenden", "Show") : L.T("Ausblenden", "Hide"), () => { input.Hidden = !input.Hidden; Changed(); }));
                m.Items.Add(new ToolStripSeparator());
            }
            m.Items.Add(App.MI(e.Hidden ? L.T("Bildschirm einblenden", "Show this screen") : L.T("Bildschirm ausblenden", "Hide this screen"),
                () => { e.Hidden = !e.Hidden; Changed(); }));
            m.Items.Add(App.MI(L.T("Eingang hinzufügen …", "Add an input …"), () => Ask(L.T("Eingang hinzufügen", "Add an input"),
                L.T("Wert des Eingangs (z. B. 0x13 oder hdmi2):", "Value of the input (e.g. 0x13 or hdmi2):"), "", s =>
                {
                    int v;
                    if (!InputNames.TryParse(s, out v)) { app.Notify(L.T("Unbekannter Wert: ", "Unknown value: ") + s, ToolTipIcon.Info); return; }
                    if (!e.Inputs.Exists(i => i.Value == v)) e.Inputs.Add(new InputSetting { Value = v });
                })));
            if (r.I != null)
            {
                var input = r.I;
                m.Items.Add(App.MI(L.T("Eingang entfernen", "Remove this input"), () => { e.Inputs.Remove(input); Changed(); }));
            }
            m.Items.Add(App.MI(L.T("Liste zurücksetzen", "Reset the list"), () =>
            {
                // asks the monitor again for its inputs at the next reading
                e.Inputs.Clear(); e.Caps = null; e.CapsRead = false; e.Hidden = false;
                app.SaveSettings();
                app.RefreshInputs(() => { if (!IsDisposed) { Build(); Relayout(); } });
            }));
            m.Show(this, at);
        }

        /// <summary>A question in a dialog: the popup closes for it (it would lose the focus anyway) and opens again afterwards.</summary>
        void Ask(string title, string prompt, string value, Action<string> apply)
        {
            var a = app;
            a.Post(() =>
            {
                a.CloseFlyout();
                string s = InputDialog.Ask(a, title, prompt, value);
                if (!string.IsNullOrWhiteSpace(s)) { apply(s.Trim()); a.SaveSettings(); }
                a.OpenFlyout(Tools.Input, null, Rectangle.Empty);
            });
        }

        void UpdateHint()
        {
            string text = hot != "eye" ? null : showHidden ? L.T("Ausgeblendete verbergen", "Hide what is hidden")
                : L.T("Ausgeblendete zeigen · Rechtsklick auf einen Eingang: umbenennen, ausblenden …", "Show what is hidden · right-click an input: rename, hide …");
            ShowHint(text, eyeBtn);
        }
    }
}
