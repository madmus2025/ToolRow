using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ToolRow
{
    /// <summary>The bar itself: registered as a Windows "AppBar" so it reserves screen space like the taskbar.</summary>
    public class DockForm : Form
    {
        readonly App app;
        public readonly ItemPanel Panel;
        readonly int callbackMsg, taskbarCreatedMsg;
        bool appBar;
        Rectangle lastRequest = Rectangle.Empty, lastApproved = Rectangle.Empty;

        public DockForm(App app)
        {
            this.app = app;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "ToolRow";
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            Panel = new ItemPanel(app);
            Panel.Source = () => app.Store.Items;
            Panel.Dock = DockStyle.Fill;
            Controls.Add(Panel);
            callbackMsg = Native.RegisterWindowMessage("ToolRow.AppBar");
            taskbarCreatedMsg = Native.RegisterWindowMessage("TaskbarCreated");
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        }

        void OnDisplayChanged(object s, EventArgs e)
        {
            if (!IsHandleCreated) return;
            BeginInvoke(new Action(() => { lastRequest = Rectangle.Empty; Reposition(); }));
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        bool Floating { get { return app.Settings.Edge == "float"; } }

        public void ApplySettings()
        {
            string e = app.Settings.Edge;
            Panel.Vertical = e == "left" || e == "right";
            Panel.GripSize = Floating ? app.S(12) : 0;
            Panel.Align = app.Settings.Align;
            Panel.DoLayout();           // the alignment alone does not change the size, so no resize would lay it out
            Native.SetAccent(Handle, app.GlassActive ? 4 : 0, app.Theme.GlassTint);
            Native.SetCorners(Handle, Floating ? 2 : 1);
            lastRequest = Rectangle.Empty;
            if (app.Settings.Visible)
            {
                if (!Visible) Show();
                Reposition();
            }
            else
            {
                RemoveAppBar();
                Hide();
            }
            Panel.Invalidate();
        }

        static int EdgeCode(string e)
        {
            switch (e)
            {
                case "top": return Native.ABE_TOP;
                case "left": return Native.ABE_LEFT;
                case "right": return Native.ABE_RIGHT;
                default: return Native.ABE_BOTTOM;
            }
        }

        Native.APPBARDATA NewData()
        {
            var d = new Native.APPBARDATA();
            d.cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA));
            d.hWnd = Handle;
            return d;
        }

        public void Reposition()
        {
            if (!app.Settings.Visible || IsDisposed) return;
            Screen scr = app.TargetScreen();
            if (Floating)
            {
                RemoveAppBar();
                Rectangle wa = scr.WorkingArea;
                Size s = Panel.MeasureBar((int)(wa.Width * 0.9));
                int x = app.Settings.FloatX, y = app.Settings.FloatY;
                if (x == int.MinValue || !OnSomeScreen(new Rectangle(x, y, s.Width, s.Height)))
                {
                    x = wa.Left + (wa.Width - s.Width) / 2;
                    y = wa.Bottom - s.Height - app.S(16);
                }
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, s.Width, s.Height, Native.SWP_NOACTIVATE);
                Panel.DoLayout();
                return;
            }

            int abe = EdgeCode(app.Settings.Edge);
            bool vertical = abe == Native.ABE_LEFT || abe == Native.ABE_RIGHT;
            Rectangle mon = scr.Bounds;
            if (!appBar)
            {
                var abd = NewData();
                abd.uCallbackMessage = callbackMsg;
                Native.SHAppBarMessage(Native.ABM_NEW, ref abd);
                appBar = true;
                lastRequest = Rectangle.Empty;
            }
            int len = vertical ? mon.Height : mon.Width;
            Size sz = Panel.MeasureBar(len);
            int thick = vertical ? sz.Width : sz.Height;
            Rectangle r = Query(abe, mon, thick);
            int realLen = vertical ? r.Height : r.Width;
            if (realLen != len)
            {
                Size sz2 = Panel.MeasureBar(realLen);
                int t2 = vertical ? sz2.Width : sz2.Height;
                if (t2 != thick) { thick = t2; r = Query(abe, mon, thick); }
            }
            if (r != lastRequest)
            {
                lastRequest = r;
                var abd = NewData();
                abd.uEdge = abe;
                abd.rc = new Native.RECT(r);
                Native.SHAppBarMessage(Native.ABM_SETPOS, ref abd);
                lastApproved = abd.rc.ToRectangle();
            }
            r = lastApproved;
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, r.X, r.Y, r.Width, r.Height, Native.SWP_NOACTIVATE);
            Panel.DoLayout();
        }

        static bool OnSomeScreen(Rectangle r)
        {
            foreach (var s in Screen.AllScreens)
                if (s.WorkingArea.IntersectsWith(r) && s.WorkingArea.Contains(new Point(r.X + r.Width / 2, r.Y + r.Height / 2))) return true;
            return false;
        }

        Rectangle Query(int abe, Rectangle mon, int thick)
        {
            var abd = NewData();
            abd.uEdge = abe;
            abd.rc = new Native.RECT(Side(abe, mon, thick));
            Native.SHAppBarMessage(Native.ABM_QUERYPOS, ref abd);
            return Side(abe, abd.rc.ToRectangle(), thick);
        }

        static Rectangle Side(int abe, Rectangle r, int thick)
        {
            switch (abe)
            {
                case Native.ABE_LEFT: return new Rectangle(r.Left, r.Top, thick, r.Height);
                case Native.ABE_RIGHT: return new Rectangle(r.Right - thick, r.Top, thick, r.Height);
                case Native.ABE_TOP: return new Rectangle(r.Left, r.Top, r.Width, thick);
                default: return new Rectangle(r.Left, r.Bottom - thick, r.Width, thick);
            }
        }

        public void RemoveAppBar()
        {
            if (appBar && IsHandleCreated)
            {
                var abd = NewData();
                Native.SHAppBarMessage(Native.ABM_REMOVE, ref abd);
            }
            appBar = false;
            lastRequest = Rectangle.Empty;
        }

        protected override void WndProc(ref Message m)
        {
            if (callbackMsg != 0 && m.Msg == callbackMsg)
            {
                int code = m.WParam.ToInt32();
                if (code == Native.ABN_POSCHANGED && appBar) BeginInvoke(new Action(Reposition));
                else if (code == Native.ABN_FULLSCREENAPP)
                {
                    bool fs = m.LParam != IntPtr.Zero;
                    Native.SetWindowPos(Handle, fs ? Native.HWND_BOTTOM : Native.HWND_TOPMOST, 0, 0, 0, 0,
                        Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                }
                return;
            }
            if (taskbarCreatedMsg != 0 && m.Msg == taskbarCreatedMsg)
            {
                appBar = false;
                lastRequest = Rectangle.Empty;
                BeginInvoke(new Action(Reposition));
            }
            if (m.Msg == Native.WM_HOTKEY) { app.ShowSearch(); return; }
            if (m.Msg == Native.WM_EXITSIZEMOVE && Floating)
            {
                app.Settings.FloatX = Left; app.Settings.FloatY = Top;
                app.SaveSettings();
            }
            base.WndProc(ref m);
            if (appBar && (m.Msg == Native.WM_WINDOWPOSCHANGED || m.Msg == Native.WM_ACTIVATE))
            {
                var abd = NewData();
                Native.SHAppBarMessage(m.Msg == Native.WM_ACTIVATE ? Native.ABM_ACTIVATE : Native.ABM_WINDOWPOSCHANGED, ref abd);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            RemoveAppBar();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            // the bar is the app: closing it (Alt+F4, Task Manager "close") ends ToolRow cleanly
            app.Post(app.Exit);
        }
    }

    /// <summary>Popup list that opens when a group (stack) in the bar is clicked.</summary>
    public class GroupPopup : Form
    {
        readonly App app;
        public readonly DockItem Group;
        public readonly ItemPanel Panel;
        public readonly bool Spring;
        readonly Rectangle anchor;
        readonly Timer watch;

        public GroupPopup(App app, DockItem group, Rectangle anchor, bool spring)
        {
            this.app = app; Group = group; this.anchor = anchor; Spring = spring;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = group.Name;
            Panel = new ItemPanel(app);
            Panel.ListMode = true;
            Panel.Group = group;
            Panel.Source = () => group.Children;
            Panel.Dock = DockStyle.Fill;
            Controls.Add(Panel);
            Relayout();
            if (spring)
            {
                watch = new Timer { Interval = 200 };
                watch.Tick += delegate
                {
                    if (Control.MouseButtons == MouseButtons.None && !Rectangle.Inflate(Bounds, app.S(8), app.S(8)).Contains(Cursor.Position))
                        app.ClosePopup();
                };
                watch.Start();
            }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= Native.CS_DROPSHADOW;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                if (Spring) cp.ExStyle |= Native.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return Spring; } }

        public void Relayout()
        {
            Size s = Panel.MeasureList();
            Screen scr = Screen.FromRectangle(anchor);
            Rectangle wa = scr.WorkingArea, b = scr.Bounds;
            int gap = app.S(6), x, y;
            string e = app.Settings.Edge;
            if (e == "left") { x = anchor.Right + gap; y = anchor.Top; }
            else if (e == "right") { x = anchor.Left - gap - s.Width; y = anchor.Top; }
            else if (e == "top") { x = anchor.Left + (anchor.Width - s.Width) / 2; y = anchor.Bottom + gap; }
            else
            {
                x = anchor.Left + (anchor.Width - s.Width) / 2;
                y = anchor.Top - gap - s.Height;
                if (y < wa.Top) y = anchor.Bottom + gap;
            }
            s.Height = Math.Min(s.Height, wa.Height - 2 * gap);
            x = Math.Max(b.Left + gap, Math.Min(x, b.Right - s.Width - gap));
            y = Math.Max(b.Top + gap, Math.Min(y, b.Bottom - s.Height - gap));
            Bounds = new Rectangle(x, y, s.Width, s.Height);
            Panel.DoLayout();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Native.SetCorners(Handle, 2);
            if (!Spring) { Native.SetForegroundWindow(Handle); Activate(); }
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (!Spring && !Panel.IsDragging && !app.MenuOpen) app.Post(() => { if (app.Popup == this) app.ClosePopup(); });
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) app.ClosePopup();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (watch != null) { watch.Stop(); watch.Dispose(); }
            base.OnFormClosed(e);
        }
    }

    /// <summary>Small themed tooltip that never takes focus and lets the mouse through.</summary>
    public class HintForm : Form
    {
        readonly App app;
        string text = "";

        public HintForm(App app)
        {
            this.app = app;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOPMOST;
                cp.ClassStyle |= Native.CS_DROPSHADOW;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetCorners(Handle, 3);
        }

        /// <summary>side: above | below | left | right | null (derive from dock edge)</summary>
        public void ShowAt(string t, Rectangle anchor, string side)
        {
            text = t ?? "";
            Size sz = Measure(app, text);
            int w = sz.Width, h = sz.Height, gap = app.S(8);
            if (side == null)
            {
                string e = app.Settings.Edge;
                side = e == "top" ? "below" : e == "left" ? "right" : e == "right" ? "left" : "above";
            }
            int x, y;
            switch (side)
            {
                case "below": x = anchor.Left + (anchor.Width - w) / 2; y = anchor.Bottom + gap; break;
                case "right": x = anchor.Right + gap; y = anchor.Top + (anchor.Height - h) / 2; break;
                case "left": x = anchor.Left - gap - w; y = anchor.Top + (anchor.Height - h) / 2; break;
                default: x = anchor.Left + (anchor.Width - w) / 2; y = anchor.Top - gap - h; break;
            }
            Rectangle scr = Screen.FromRectangle(anchor).Bounds;
            x = Math.Max(scr.Left + 2, Math.Min(x, scr.Right - w - 2));
            y = Math.Max(scr.Top + 2, Math.Min(y, scr.Bottom - h - 2));
            Bounds = new Rectangle(x, y, w, h);
            if (!Visible) Show();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, x, y, w, h, Native.SWP_NOACTIVATE);
            Invalidate();
        }

        public void HideHint()
        {
            if (Visible) Hide();
        }

        internal static Size Measure(App app, string text)
        {
            Size ts = TextRenderer.MeasureText(text, app.UiFont);
            return new Size(ts.Width + app.S(18), ts.Height + app.S(10));
        }

        /// <summary>The tooltip's look; also used by tools/Screenshots.cs.</summary>
        internal static void PaintHint(Graphics g, App app, string text, Rectangle r)
        {
            var th = app.Theme;
            using (var b = new SolidBrush(th.PopupBg)) g.FillRectangle(b, r);
            using (var p = new Pen(th.Border)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            TextRenderer.DrawText(g, text, app.UiFont, r, th.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintHint(e.Graphics, app, text, ClientRectangle);
        }
    }
}
