using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace ToolRow
{
    /// <summary>The popup of a tool (volume mixer, screen brightness): next to its icon, closes when it loses the focus.</summary>
    public class ToolPopup : Form
    {
        readonly App app;
        readonly Rectangle anchor;
        readonly Screen screen;             // without an anchor: stays on the screen it opened on
        public readonly ToolInfo Tool;
        public readonly FlyoutView View;

        public ToolPopup(App app, ToolInfo tool, Rectangle anchor, FlyoutView view)
        {
            this.app = app; Tool = tool; this.anchor = anchor; View = view;
            screen = Screen.FromPoint(Cursor.Position);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = tool.Name;
            BackColor = app.Theme.PopupBg;
            view.Host = this;
            view.Dock = DockStyle.Fill;
            Controls.Add(view);
            view.Reload();
            Relayout();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= Native.CS_DROPSHADOW;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        public void Relayout()
        {
            Bounds = PopupPlacement.Place(app, anchor, View.Measure(), screen);
            View.DoLayout();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetAccent(Handle, app.GlassActive ? 4 : 0, app.Theme.GlassTint);
            Native.SetCorners(Handle, 2);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.SetForegroundWindow(Handle);
            Activate();
            View.Focus();
            View.Start();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!app.MenuOpen && !View.Dragging) app.Post(() => { if (app.Flyout == this) app.CloseFlyout(); });
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { app.CloseFlyout(); e.Handled = true; }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            View.Stop();
            app.Hint.HideHint();
            base.OnFormClosed(e);
        }
    }

    /// <summary>
    /// What a tool popup shows, drawn in the style of the Windows 11 flyouts: a header with the title and buttons,
    /// rows with an icon tile, a name and a slider. Painted into one frame so the glass effect shows through.
    /// </summary>
    public abstract class FlyoutView : Control
    {
        protected readonly App app;
        internal ToolPopup Host;
        Bitmap frame;
        string hintShown;

        protected FlyoutView(App app)
        {
            this.app = app;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.DoubleBuffer, false);
        }

        protected int HeaderH { get { return app.S(48); } }

        public abstract Size Measure();
        public abstract void DoLayout();
        /// <summary>Reads the data again (called before the popup is placed).</summary>
        public virtual void Reload() { }
        /// <summary>The popup is on screen: start timers.</summary>
        public virtual void Start() { }
        public virtual void Stop() { }
        /// <summary>A slider is being dragged: losing the focus must not close the popup then.</summary>
        internal virtual bool Dragging { get { return false; } }
        protected abstract void Render(Graphics g, bool glass);

        /// <summary>The content changed its height: place the popup again.</summary>
        protected void Relayout()
        {
            if (Host != null && Host.IsHandleCreated) Host.Relayout(); else DoLayout();
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            if (frame == null || frame.Width != Width || frame.Height != Height)
            {
                if (frame != null) frame.Dispose();
                frame = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
                frame.SetResolution(96f * app.ScaleF, 96f * app.ScaleF);
            }
            using (var g = Graphics.FromImage(frame)) Render(g, app.GlassActive);
            IntPtr hdc = e.Graphics.GetHdc();
            try { Native.BlitArgb(hdc, frame); }
            finally { e.Graphics.ReleaseHdc(hdc); }
        }

        /// <summary>The popup as it looks on screen, for tools/Screenshots.cs.</summary>
        protected Bitmap RenderBitmap(bool glass)
        {
            var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            bmp.SetResolution(96f * app.ScaleF, 96f * app.ScaleF);
            using (var g = Graphics.FromImage(bmp)) Render(g, glass);
            return bmp;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && frame != null) { frame.Dispose(); frame = null; }
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------ shared drawing

        protected Font GlyphFont(int px) { return new Font("Segoe MDL2 Assets", app.S(px), GraphicsUnit.Pixel); }

        protected void GlyphButton(Graphics g, Theme th, Rectangle r, string glyph, bool isHot, Font f, Brush b)
        {
            if (isHot) Theme.FillRound(g, r, th.Hover, app.S(4));
            using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(glyph, f, b, new RectangleF(r.X, r.Y + app.S(1), r.Width, r.Height), c);
        }

        /// <summary>The icon tile of a row: tinted with the accent (the device, a screen) or neutral (system sounds).</summary>
        protected void Tile(Graphics g, Theme th, Rectangle r, string glyph, Font glyphs, bool accent, Color? glyphColor = null)
        {
            Theme.FillRound(g, r, accent ? Color.FromArgb(th.Dark ? 80 : 48, th.Accent) : th.TileBg, app.S(7));
            using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            using (var gb = new SolidBrush(glyphColor ?? (accent ? th.AccentText : th.Text)))
                g.DrawString(glyph, glyphs, gb, new RectangleF(r.X, r.Y + app.S(1), r.Width, r.Height), c);
        }

        protected void DrawSlider(Graphics g, Theme th, Rectangle t, float v, float level, bool mute, bool isHot)
        {
            float h = Math.Max(2f, app.S(4)), cy = t.Y + t.Height / 2f, x0 = t.X, w = t.Width;
            float xv = x0 + v * w;
            // like the sliders of Windows 11: the accent lightened on dark, darkened on light (also readable with a grey accent)
            Color fill = mute ? (th.Dark ? Color.FromArgb(120, 120, 120) : Color.FromArgb(160, 160, 160)) : th.AccentText;
            FillPill(g, new RectangleF(x0, cy - h / 2, w, h), th.Dark ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(60, 0, 0, 0));
            if (xv - x0 > 0.5f) FillPill(g, new RectangleF(x0, cy - h / 2, xv - x0, h), fill);
            // what is playing right now, as a light band inside the filled part (Windows measures before the volume)
            if (!mute && level > 0.004f && xv - x0 > 1)
                FillPill(g, new RectangleF(x0, cy - h / 2, (xv - x0) * level, h), Color.FromArgb(th.Dark ? 150 : 165, 255, 255, 255));
            // thumb in the Windows 11 style: a ring with a dot that grows under the mouse
            float ro = app.S(10), ri = isHot ? app.S(7) : app.S(5);
            var outer = new RectangleF(xv - ro, cy - ro, 2 * ro, 2 * ro);
            using (var b = new SolidBrush(th.Dark ? Color.FromArgb(69, 69, 69) : Color.White)) g.FillEllipse(b, outer);
            using (var p = new Pen(th.Dark ? Color.FromArgb(50, 255, 255, 255) : Color.FromArgb(45, 0, 0, 0), 1f)) g.DrawEllipse(p, outer);
            using (var b = new SolidBrush(fill)) g.FillEllipse(b, xv - ri, cy - ri, 2 * ri, 2 * ri);
        }

        /// <summary>An on/off switch in the style of Windows 11.</summary>
        protected void DrawSwitch(Graphics g, Theme th, Rectangle r, bool on, bool isHot)
        {
            var rf = new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1);
            float knob = r.Height * (isHot ? 0.32f : 0.27f), cy = r.Y + r.Height / 2f;
            if (on)
            {
                FillPill(g, rf, th.AccentText);
                float cx = r.Right - r.Height / 2f;
                using (var b = new SolidBrush(th.Dark ? Color.Black : Color.White)) g.FillEllipse(b, cx - knob, cy - knob, 2 * knob, 2 * knob);
            }
            else
            {
                using (var p = Theme.RoundRect(rf, rf.Height / 2)) using (var pen = new Pen(th.SubText, Math.Max(1f, app.S(1)))) g.DrawPath(pen, p);
                float cx = r.X + r.Height / 2f;
                using (var b = new SolidBrush(th.SubText)) g.FillEllipse(b, cx - knob, cy - knob, 2 * knob, 2 * knob);
            }
        }

        protected static void FillPill(Graphics g, RectangleF r, Color c)
        {
            using (var p = Theme.RoundRect(r, r.Height / 2)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        /// <summary>Shows a tooltip above r (null hides it); does nothing while the same text is shown.</summary>
        protected void ShowHint(string text, Rectangle r)
        {
            if (text == hintShown) return;
            hintShown = text;
            if (text == null) app.Hint.HideHint();
            else app.Hint.ShowAt(text, RectangleToScreen(r), "above");
        }

        protected void HideHint() { app.Hint.HideHint(); hintShown = null; }
    }
}
