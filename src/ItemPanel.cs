using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ToolRow
{
    public enum DropMode { None, Insert, Into, OpenWith, CopyTo, MakeGroup, Recycle }

    public class DropInfo
    {
        public DropMode Mode; public int Index; public DockItem Target;
        public string DraggedId; public string[] Files; public string Url; public string UrlTitle;
        public List<DockItem> List; public DockItem Group;
    }

    /// <summary>
    /// Draws a list of dock items either as an icon bar (the dock) or as a vertical list (group popup),
    /// and handles click, drag-reorder and drag&drop from Explorer / browsers.
    /// </summary>
    public class ItemPanel : Control
    {
        class Cell { public DockItem Item; public Rectangle R; }

        readonly App app;
        public Func<List<DockItem>> Source;
        public DockItem Group;
        public bool ListMode;
        public bool Vertical;
        public int GripSize;
        /// <summary>Where the icons sit along the bar: "start" (left/top), "center" or "end" (right/bottom).</summary>
        public string Align;
        public bool IsDragging { get { return dragging; } }

        readonly List<Cell> cells = new List<Cell>();
        Rectangle runAllRect;
        bool runAllHover;
        int hover = -1, press = -1, flash = -1;
        Point pressPt;
        bool dragging;
        readonly Timer flashTimer = new Timer(), hintTimer = new Timer(), springTimer = new Timer();
        DropMode dropMode = DropMode.None;
        int dropIndex = -1, dropTarget = -1;
        string lastHint;
        DockItem springItem; Rectangle springRect;
        Bitmap frame;
        // per-drag cache of the data object contents
        IDataObject lastData; string cId; string[] cFiles; string cUrl, cTitle;
        DockItem dwellItem; DateTime dwellSince;

        public ItemPanel(App app)
        {
            this.app = app;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.DoubleBuffer | ControlStyles.Selectable, false);
            AllowDrop = true;
            flashTimer.Interval = 320; flashTimer.Tick += delegate { flashTimer.Stop(); flash = -1; Invalidate(); };
            hintTimer.Interval = 450; hintTimer.Tick += delegate { ShowHoverHint(); };
            springTimer.Interval = 700;
            springTimer.Tick += delegate
            {
                springTimer.Stop();
                if (springItem != null) app.OpenGroupPopup(springItem, springRect, true);
            };
        }

        List<DockItem> Items { get { var l = Source == null ? null : Source(); return l ?? new List<DockItem>(); } }
        int IconPx { get { return ListMode ? app.S(24) : app.IconPx; } }
        int Pad { get { return app.S(4); } }
        int CellSize { get { return IconPx + 2 * Pad; } }
        int EdgeGap { get { return app.S(2); } }
        int HeaderH { get { return app.S(38); } }
        int RowH { get { return IconPx + app.S(12); } }

        // ------------------------------------------------------------------ layout

        List<Rectangle> Flow(List<DockItem> items, int avail, out int lines, out int used)
        {
            var rects = new List<Rectangle>();
            int cell = CellSize, sepW = Math.Max(app.S(8), cell / 3), m = EdgeGap, start = m + GripSize;
            int x = start, line = 0, max = start;
            var lineOf = new List<int>();
            var lineEnd = new List<int>();
            foreach (var it in items)
            {
                int w = it.IsSep ? sepW : cell;
                if (x + w > avail - m && x > start) { lineEnd.Add(x); line++; x = start; }
                rects.Add(Vertical ? new Rectangle(m + line * cell, x, cell, w) : new Rectangle(x, m + line * cell, w, cell));
                lineOf.Add(line);
                x += w;
                if (x > max) max = x;
            }
            lineEnd.Add(x);
            lines = line + 1;
            used = max + m;
            // centered or at the end: each line on its own, so a wrapped last line lines up too
            bool center = Align == "center", end = Align == "end";
            if (center || end)
                for (int i = 0; i < rects.Count; i++)
                {
                    int free = avail - m - lineEnd[lineOf[i]];
                    if (free <= 0) continue;
                    int d = center ? free / 2 : free;
                    var r = rects[i];
                    if (Vertical) r.Y += d; else r.X += d;
                    rects[i] = r;
                }
            return rects;
        }

        public Size MeasureBar(int maxLength)
        {
            var items = Items;
            int lines, used;
            Flow(items, maxLength, out lines, out used);
            if (items.Count == 0) used = Math.Min(maxLength, GripSize + app.S(430));
            int thick = lines * CellSize + 2 * EdgeGap;
            return Vertical ? new Size(thick, used) : new Size(used, thick);
        }

        public Size MeasureList()
        {
            int h = HeaderH + app.S(4);
            var items = Items;
            foreach (var it in items) h += it.IsSep ? app.S(9) : RowH;
            if (items.Count == 0) h += RowH;
            return new Size(app.S(290), h + app.S(6));
        }

        public void DoLayout()
        {
            cells.Clear();
            var items = Items;
            if (ListMode)
            {
                int y = HeaderH + app.S(4), x = app.S(6), w = Width - app.S(12);
                foreach (var it in items)
                {
                    int h = it.IsSep ? app.S(9) : RowH;
                    cells.Add(new Cell { Item = it, R = new Rectangle(x, y, w, h) });
                    y += h;
                }
                Size ts = TextRenderer.MeasureText(RunAllText, app.UiFont);
                runAllRect = new Rectangle(Width - ts.Width - app.S(20), app.S(7), ts.Width + app.S(12), HeaderH - app.S(14));
            }
            else
            {
                int lines, used;
                var rects = Flow(items, Vertical ? Height : Width, out lines, out used);
                for (int i = 0; i < items.Count; i++) cells.Add(new Cell { Item = items[i], R = rects[i] });
            }
            if (hover >= cells.Count) hover = -1;
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); DoLayout(); }

        int HitIndex(Point p)
        {
            for (int i = 0; i < cells.Count; i++) if (cells[i].R.Contains(p)) return i;
            return -1;
        }

        // ------------------------------------------------------------------ painting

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
            using (var g = Graphics.FromImage(frame)) Render(g);
            IntPtr hdc = e.Graphics.GetHdc();
            try { Native.BlitArgb(hdc, frame); }
            finally { e.Graphics.ReleaseHdc(hdc); }
        }

        /// <summary>
        /// Renders the panel exactly like OnPaint, optionally with a hovered cell and an insert marker.
        /// Used by tools/Screenshots.cs to make the README pictures from the real drawing code.
        /// </summary>
        internal Bitmap RenderFrame(int hoverIndex, int insertIndex)
        {
            DoLayout();
            hover = hoverIndex;
            if (insertIndex >= 0) { dropMode = DropMode.Insert; dropIndex = insertIndex; }
            var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            bmp.SetResolution(96f * app.ScaleF, 96f * app.ScaleF);
            using (var g = Graphics.FromImage(bmp)) Render(g);
            hover = -1; dropMode = DropMode.None; dropIndex = -1;
            return bmp;
        }

        internal Rectangle CellBounds(int index) { return index >= 0 && index < cells.Count ? cells[index].R : Rectangle.Empty; }

        void Render(Graphics g)
        {
            Theme th = app.Theme;
            bool glass = !ListMode && app.GlassActive;
            g.Clear(glass ? Color.FromArgb(0, 0, 0, 0) : (ListMode ? th.PopupBg : th.Bg));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = glass ? TextRenderingHint.AntiAliasGridFit : TextRenderingHint.ClearTypeGridFit;
            var items = Items;
            if (GripSize > 0) DrawGrip(g, th);
            if (ListMode) DrawHeader(g, th);
            if (items.Count == 0) DrawEmpty(g, th);
            for (int i = 0; i < cells.Count; i++) DrawCell(g, th, i);
            DrawInsertMarker(g, th);
            if (ListMode) using (var pen = new Pen(th.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        void DrawCell(Graphics g, Theme th, int i)
        {
            var c = cells[i]; var it = c.Item; var r = c.R;
            if (it.IsSep)
            {
                using (var pen = new Pen(th.Sep, Math.Max(1, app.S(1))))
                {
                    if (ListMode) { int y = r.Y + r.Height / 2; g.DrawLine(pen, r.X + app.S(8), y, r.Right - app.S(8), y); }
                    else if (Vertical) { int y = r.Y + r.Height / 2; g.DrawLine(pen, r.X + r.Width / 4, y, r.Right - r.Width / 4, y); }
                    else { int x = r.X + r.Width / 2; g.DrawLine(pen, x, r.Y + r.Height / 4, x, r.Bottom - r.Height / 4); }
                }
                return;
            }
            Rectangle hr = Rectangle.Inflate(r, -app.S(1), -app.S(1));
            int rad = app.S(4);
            bool isTarget = dropTarget == i && dropMode != DropMode.None && dropMode != DropMode.Insert;
            if (isTarget)
            {
                Theme.FillRound(g, hr, Color.FromArgb(110, th.Accent), rad);
                using (var p = new Pen(th.Accent, Math.Max(1, app.S(1)))) using (var path = Theme.RoundRect(hr, rad)) g.DrawPath(p, path);
            }
            else if (flash == i || (press == i && hover == i)) Theme.FillRound(g, hr, th.Press, rad);
            else if (hover == i) Theme.FillRound(g, hr, th.Hover, rad);

            int px = IconPx;
            Rectangle ir = ListMode
                ? new Rectangle(r.X + app.S(8), r.Y + (r.Height - px) / 2, px, px)
                : new Rectangle(r.X + (r.Width - px) / 2, r.Y + (r.Height - px) / 2, px, px);
            if (it.IsGroup) DrawGroupTile(g, th, it, ir);
            else DrawIcon(g, th, it, ir);

            if (ListMode)
            {
                var tr = new RectangleF(ir.Right + app.S(10), r.Y, r.Right - ir.Right - app.S(14), r.Height);
                using (var b = new SolidBrush(th.Text))
                using (var sf = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                    g.DrawString(it.Name ?? "", app.UiFont, b, tr, sf);
            }
        }

        void DrawIcon(Graphics g, Theme th, DockItem it, Rectangle ir)
        {
            Bitmap bmp = IconCache.Get(app.FullPath(it), ir.Width);
            if (bmp != null) DrawBitmap(g, bmp, ir);
            else DrawPlaceholder(g, th, it.Name, ir);
        }

        public static void DrawBitmap(Graphics g, Bitmap bmp, Rectangle r)
        {
            var im = g.InterpolationMode; var po = g.PixelOffsetMode;
            if (bmp.Width == r.Width && bmp.Height == r.Height) { g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half; }
            else { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; }
            g.DrawImage(bmp, r);
            g.InterpolationMode = im; g.PixelOffsetMode = po;
        }

        public static void DrawPlaceholder(Graphics g, Theme th, string name, Rectangle ir)
        {
            Theme.FillRound(g, ir, Color.FromArgb(50, th.Text), Math.Max(2, ir.Width / 6));
            string s = string.IsNullOrEmpty(name) ? "?" : name.Trim().Substring(0, Math.Min(1, name.Trim().Length)).ToUpperInvariant();
            using (var f = new Font("Segoe UI Semibold", Math.Max(6f, ir.Height * 0.5f), GraphicsUnit.Pixel))
            using (var b = new SolidBrush(th.Text))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(s, f, b, ir, sf);
        }

        void DrawGroupTile(Graphics g, Theme th, DockItem grp, Rectangle ir)
        {
            Theme.FillRound(g, ir, th.TileBg, Math.Max(2, ir.Width / 6));
            var kids = new List<DockItem>();
            if (grp.Children != null)
                foreach (var k in grp.Children) if (k.IsLink) { kids.Add(k); if (kids.Count == 4) break; }
            int gap = Math.Max(1, ir.Width / 10);
            int sub = (ir.Width - 3 * gap) / 2;
            for (int k = 0; k < kids.Count; k++)
            {
                var r = new Rectangle(ir.X + gap + (k % 2) * (sub + gap), ir.Y + gap + (k / 2) * (sub + gap), sub, sub);
                Bitmap b = IconCache.Get(app.FullPath(kids[k]), app.IconPx);
                if (b != null) DrawBitmap(g, b, r);
                else Theme.FillRound(g, r, Color.FromArgb(60, th.Text), 1);
            }
        }

        void DrawGrip(Graphics g, Theme th)
        {
            using (var b = new SolidBrush(Color.FromArgb(150, th.SubText)))
            {
                int d = Math.Max(2, app.S(2));
                int cx = EdgeGap + GripSize / 2;
                for (int y = app.S(7); y + d <= Height - app.S(6); y += d * 2)
                {
                    g.FillRectangle(b, cx - d - d / 2, y, d, d);
                    g.FillRectangle(b, cx + d / 2, y, d, d);
                }
            }
        }

        static string RunAllText { get { return L.T("Alle starten ▸", "Launch all ▸"); } }

        void DrawHeader(Graphics g, Theme th)
        {
            string name = Group == null ? "" : (Group.Name ?? L.T("Gruppe", "Group"));
            var nameRect = new RectangleF(app.S(14), 0, Math.Max(10, runAllRect.Left - app.S(18)), HeaderH);
            using (var b = new SolidBrush(th.Text))
            using (var sf = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(name, app.UiFontBold, b, nameRect, sf);
            if (runAllHover) Theme.FillRound(g, runAllRect, th.Hover, app.S(4));
            using (var ab = new SolidBrush(th.AccentText))
            using (var sf2 = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(RunAllText, app.UiFont, ab, runAllRect, sf2);
            using (var pen = new Pen(th.Border)) g.DrawLine(pen, app.S(10), HeaderH, Width - app.S(10), HeaderH);
        }

        static bool loggedEmptyBar;

        void DrawEmpty(Graphics g, Theme th)
        {
            if (!ListMode && !loggedEmptyBar && app.Store != null)
            {
                // once per run: what the store holds when the bar shows itself empty (hunting the empty bar after logon)
                loggedEmptyBar = true;
                var l = Source == null ? null : Source();
                App.Log("Bar drawn empty | store has " + app.Store.Items.Count + " entries | source "
                    + (l == null ? "null" : ReferenceEquals(l, app.Store.Items) ? "is the store list" : "is another list (" + l.Count + ")"));
            }
            string s = ListMode
                ? L.T("Leer – Dateien hierher ziehen", "Empty – drag files here")
                : L.T("Programme, Ordner oder Links hierher ziehen  ·  Rechtsklick = Menü", "Drag programs, folders or links here  ·  Right-click = menu");
            RectangleF r = ListMode
                ? new RectangleF(app.S(14), HeaderH + app.S(4), Width - app.S(28), RowH)
                : new RectangleF(GripSize + app.S(10), 0, Width - GripSize - app.S(16), Height);
            using (var b = new SolidBrush(th.SubText))
            using (var sf = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                g.DrawString(s, app.UiFont, b, r, sf);
        }

        void DrawInsertMarker(Graphics g, Theme th)
        {
            if (dropMode != DropMode.Insert || dropIndex < 0) return;
            int t = Math.Max(2, app.S(2));
            if (cells.Count == 0)
            {
                using (var p = new Pen(th.Accent, t)) g.DrawRectangle(p, t / 2, t / 2, Width - t, Height - t);
                return;
            }
            bool after = dropIndex >= cells.Count;
            Rectangle r = cells[after ? cells.Count - 1 : dropIndex].R;
            Rectangle m = (ListMode || Vertical)
                ? new Rectangle(r.X, (after ? r.Bottom : r.Y) - t / 2, r.Width, t)
                : new Rectangle((after ? r.Right : r.X) - t / 2, r.Y + app.S(2), t, r.Height - app.S(4));
            using (var b = new SolidBrush(th.Accent)) g.FillRectangle(b, m);
        }

        // ------------------------------------------------------------------ mouse

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            hintTimer.Stop();
            app.Hint.HideHint();
            press = HitIndex(e.Location);
            pressPt = e.Location;
            if (!ListMode)
            {
                DockItem it = press >= 0 ? cells[press].Item : null;
                if (it == null || !it.IsGroup) app.ClosePopup();
                if (!Tools.HasPopup(it)) app.CloseFlyout();
            }
            if (e.Button == MouseButtons.Left && GripSize > 0 && press < 0 && !ListMode)
            {
                Form f = FindForm();
                Native.ReleaseCapture();
                Native.SendMessage(f.Handle, Native.WM_NCLBUTTONDOWN, (IntPtr)Native.HTCAPTION, IntPtr.Zero);
                return;
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (e.Button == MouseButtons.Left && press >= 0 && press < cells.Count && !dragging)
            {
                Size ds = SystemInformation.DragSize;
                if (Math.Abs(e.X - pressPt.X) > ds.Width || Math.Abs(e.Y - pressPt.Y) > ds.Height)
                {
                    if (!app.Settings.Locked) { BeginDrag(cells[press].Item); return; }
                }
            }
            if (ListMode)
            {
                bool h = runAllRect.Contains(e.Location);
                if (h != runAllHover) { runAllHover = h; Invalidate(); }
            }
            int idx = HitIndex(e.Location);
            if (idx != hover) { hover = idx; Invalidate(); HoverChanged(); }
        }

        void BeginDrag(DockItem it)
        {
            dragging = true;
            hintTimer.Stop();
            app.Hint.HideHint();
            var data = new DataObject();
            data.SetData(App.DragFormat, it.Id);
            try { DoDragDrop(data, DragDropEffects.Move); } catch { }
            dragging = false; press = -1; hover = -1;
            ClearDrop();
            Invalidate();
            app.AfterInternalDrag();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int p = press;
            press = -1;
            if (dragging) return;
            int idx = HitIndex(e.Location);
            Invalidate();
            if (ListMode && e.Button == MouseButtons.Left && runAllRect.Contains(e.Location))
            {
                var grp = Group;
                app.ClosePopupSoon();
                app.LaunchAll(grp);
                return;
            }
            if (e.Button == MouseButtons.Right)
            {
                DockItem it = idx >= 0 ? cells[idx].Item : null;
                Rectangle anchor = idx >= 0 ? RectangleToScreen(cells[idx].R) : RectangleToScreen(new Rectangle(e.X, e.Y, 1, 1));
                app.ShowContextMenu(this, it, Group, PointToScreen(e.Location), anchor);
                return;
            }
            if (idx < 0 || idx != p) return;
            DockItem item = cells[idx].Item;
            if (e.Button == MouseButtons.Left)
            {
                if (item.IsGroup) { app.ToggleGroupPopup(item, RectangleToScreen(cells[idx].R)); return; }
                if (!item.IsLink) return;
                if (Tools.IsTool(item))
                {
                    // from a group list: the list closes first, then the tool opens at the group's icon
                    if (ListMode) { app.ClosePopupSoon(); app.Post(() => app.ClickTool(item, Rectangle.Empty)); return; }
                    if (!Tools.HasPopup(item)) Flash(idx);
                    app.ClickTool(item, RectangleToScreen(cells[idx].R));
                    if (ShowsState(item)) RefreshHint(idx);
                    return;
                }
                Keys mods = ModifierKeys;
                if ((mods & Keys.Control) != 0) app.OpenLocation(item);
                else { Flash(idx); app.Launch(item, (mods & Keys.Shift) != 0); }
                if (ListMode) app.ClosePopupSoon();
            }
            else if (e.Button == MouseButtons.Middle)
            {
                if (Tools.IsMixer(item)) { app.ToggleMasterMute(); RefreshHint(idx); }
                else if (Tools.IsTool(item))
                {
                    if (ListMode) { app.ClosePopupSoon(); app.Post(() => app.ClickTool(item, Rectangle.Empty)); return; }
                    app.ClickTool(item, RectangleToScreen(cells[idx].R));
                    if (ShowsState(item)) RefreshHint(idx);
                }
                else if (item.IsGroup) app.LaunchAll(item);
                else if (item.IsLink) { Flash(idx); app.Launch(item, false); }
            }
        }

        void Flash(int i) { flash = i; flashTimer.Stop(); flashTimer.Start(); Invalidate(); }

        int wheel;

        /// <summary>
        /// The wheel over a tool icon: the volume mixer and the microphone change their volume (2 % per notch like
        /// Windows), the screen brightness all screens (5 %).
        /// </summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int idx = HitIndex(e.Location);
            ToolInfo t = idx >= 0 ? Tools.Of(cells[idx].Item) : null;
            if (t != Tools.Mixer && t != Tools.Mic && t != Tools.Brightness) { wheel = 0; return; }
            wheel += e.Delta;
            int notches = wheel / 120;
            if (notches == 0) return;
            wheel -= notches * 120;
            app.ToolWheel(t, notches);
            RefreshHint(idx);
        }

        /// <summary>Tools whose tooltip shows what a click just changed (on / muted).</summary>
        static bool ShowsState(DockItem it) { var t = Tools.Of(it); return t == Tools.Mic || t == Tools.Night; }

        /// <summary>A tool's state was read in the background: show it in the tooltip of the icon under the mouse.</summary>
        public void RefreshHint()
        {
            if (!ListMode && !dragging && hover >= 0 && hover < cells.Count && app.Hint.Visible) RefreshHint(hover);
        }

        /// <summary>Shows the tooltip of an icon right away with its current text (the mixer shows the volume in it).</summary>
        void RefreshHint(int idx)
        {
            if (ListMode || idx < 0 || idx >= cells.Count) return;
            hintTimer.Stop();
            app.Hint.ShowAt(HoverText(cells[idx].Item), RectangleToScreen(cells[idx].R), null);
        }

        /// <summary>Where an item sits on screen: its own icon, or the icon of the group it is in. Empty if not on the bar.</summary>
        internal Rectangle ScreenRectOf(DockItem it)
        {
            if (it == null || !IsHandleCreated || !Visible) return Rectangle.Empty;
            foreach (var c in cells)
                if (c.Item == it || (c.Item.IsGroup && c.Item.Children != null && c.Item.Children.Contains(it))) return RectangleToScreen(c.R);
            return Rectangle.Empty;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = -1; runAllHover = false;
            hintTimer.Stop();
            if (!ListMode) app.Hint.HideHint();
            Invalidate();
        }

        void HoverChanged()
        {
            hintTimer.Stop();
            if (ListMode) return;
            if (hover < 0 || dragging) { app.Hint.HideHint(); return; }
            if (app.Hint.Visible) ShowHoverHint(); else hintTimer.Start();
        }

        void ShowHoverHint()
        {
            hintTimer.Stop();
            if (hover < 0 || hover >= cells.Count || dragging) return;
            var it = cells[hover].Item;
            if (it.IsSep) { app.Hint.HideHint(); return; }
            app.Hint.ShowAt(HoverText(it), RectangleToScreen(cells[hover].R), null);
        }

        internal static string HoverText(DockItem it)
        {
            ToolInfo tool = Tools.Of(it);
            if (tool != null && App.Current != null)
            {
                string state = App.Current.ToolState(tool);
                return state == null ? (it.Name ?? "") : (it.Name ?? "") + "  ·  " + state;
            }
            if (!it.IsGroup) return it.Name ?? "";
            int n = it.Children == null ? 0 : it.Children.Count;
            return (it.Name ?? L.T("Gruppe", "Group")) + "  ·  " + n + L.T(" Elemente", n == 1 ? " item" : " items");
        }

        // ------------------------------------------------------------------ drag & drop

        protected override void OnDragEnter(DragEventArgs e) { base.OnDragEnter(e); lastData = null; dwellItem = null; UpdateDrop(e); }
        protected override void OnDragOver(DragEventArgs e) { base.OnDragOver(e); UpdateDrop(e); }

        protected override void OnDragLeave(EventArgs e)
        {
            base.OnDragLeave(e);
            lastData = null;
            dwellItem = null;
            ClearDrop();
            app.Hint.HideHint();
            Invalidate();
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            UpdateDrop(e);
            var info = new DropInfo
            {
                Mode = dropMode, Index = dropIndex,
                Target = dropTarget >= 0 && dropTarget < cells.Count ? cells[dropTarget].Item : null,
                List = Items, Group = Group,
                DraggedId = cId, Files = cFiles, Url = cUrl, UrlTitle = cTitle
            };
            ClearDrop();
            lastData = null;
            app.Hint.HideHint();
            Invalidate();
            // ToolRow moves the files itself. Reporting "moved" would make Explorer delete the originals too (its
            // "unoptimized move"), so the drag source hears "copied" and leaves its files alone.
            if (info.Mode == DropMode.Recycle) e.Effect = (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.None;
            if (info.Mode == DropMode.None) return;
            app.Post(() => app.HandleDrop(info));
        }

        void ClearDrop()
        {
            dropMode = DropMode.None; dropIndex = -1; dropTarget = -1;
            springItem = null; springTimer.Stop();
            lastHint = null;
        }

        void ReadData(IDataObject d)
        {
            if (d == lastData) return;
            lastData = d;
            cId = null; cFiles = null; cUrl = null; cTitle = null;
            try { if (d.GetDataPresent(App.DragFormat)) cId = d.GetData(App.DragFormat) as string; } catch { }
            if (cId != null) return;
            try
            {
                if (d.GetDataPresent(DataFormats.FileDrop))
                {
                    var f = d.GetData(DataFormats.FileDrop) as string[];
                    if (f != null && f.Length > 0) { cFiles = f; return; }
                }
            }
            catch { }
            cUrl = ReadUrl(d, out cTitle);
        }

        static string ReadUrl(IDataObject d, out string title)
        {
            title = null;
            try
            {
                string url = null;
                if (d.GetDataPresent("UniformResourceLocatorW"))
                {
                    var ms = d.GetData("UniformResourceLocatorW") as MemoryStream;
                    if (ms != null) url = Encoding.Unicode.GetString(ms.ToArray()).TrimEnd('\0').Trim();
                }
                if (string.IsNullOrEmpty(url) && d.GetDataPresent("UniformResourceLocator"))
                {
                    var ms = d.GetData("UniformResourceLocator") as MemoryStream;
                    if (ms != null) url = Encoding.Default.GetString(ms.ToArray()).TrimEnd('\0').Trim();
                }
                if (string.IsNullOrEmpty(url) && d.GetDataPresent(DataFormats.UnicodeText))
                {
                    string t = (d.GetData(DataFormats.UnicodeText) as string ?? "").Trim();
                    if (Regex.IsMatch(t, @"^https?://\S+$", RegexOptions.IgnoreCase)) url = t;
                }
                if (string.IsNullOrEmpty(url)) return null;
                if (d.GetDataPresent("FileGroupDescriptorW"))
                {
                    var ms = d.GetData("FileGroupDescriptorW") as MemoryStream;
                    if (ms != null)
                    {
                        byte[] b = ms.ToArray();
                        if (b.Length >= 4 + 592)
                        {
                            string fn = Encoding.Unicode.GetString(b, 4 + 72, 520);
                            int z = fn.IndexOf('\0');
                            if (z >= 0) fn = fn.Substring(0, z);
                            if (fn.Length > 0) title = Path.GetFileNameWithoutExtension(fn);
                        }
                    }
                }
                return url;
            }
            catch { return null; }
        }

        int NearestInsert(Point pt)
        {
            int best = Items.Count;
            for (int i = 0; i < cells.Count; i++)
            {
                var r = cells[i].R;
                bool sameLine = ListMode || (Vertical ? (pt.X >= r.Left && pt.X < r.Right) : (pt.Y >= r.Top && pt.Y < r.Bottom));
                if (!sameLine) continue;
                bool before = (ListMode || Vertical) ? pt.Y < r.Top + r.Height / 2 : pt.X < r.Left + r.Width / 2;
                if (before) return i;
                best = i + 1;
            }
            return best;
        }

        void UpdateDrop(DragEventArgs e)
        {
            ReadData(e.Data);
            Point pt = PointToClient(new Point(e.X, e.Y));
            DockItem dragged = cId != null ? app.Store.FindById(cId) : null;
            bool internalDrag = dragged != null;
            DropMode mode = DropMode.None;
            int index = -1, target = -1;
            bool onCenterLink = false;
            if (internalDrag || cFiles != null || cUrl != null)
            {
                if (!(internalDrag && dragged.IsGroup && Group != null))
                {
                    mode = DropMode.Insert;
                    index = Items.Count;
                    int hit = HitIndex(pt);
                    if (hit >= 0)
                    {
                        var c = cells[hit];
                        double rel = (ListMode || Vertical) ? (pt.Y - c.R.Y) / (double)c.R.Height : (pt.X - c.R.X) / (double)c.R.Width;
                        bool center = !c.Item.IsSep && c.Item != dragged && rel > 0.22 && rel < 0.78;
                        if (center && c.Item.IsGroup && !(internalDrag && dragged.IsGroup)) { mode = DropMode.Into; target = hit; }
                        else if (center && !internalDrag && cFiles != null && Tools.Of(c.Item) == Tools.Bin) { mode = DropMode.Recycle; target = hit; }
                        else if (center && c.Item.IsLink && (internalDrag || !Tools.IsTool(c.Item)))
                        {
                            if (internalDrag)
                            {
                                // like on a phone: only after resting on an icon for a moment does it become "make a group"
                                if (!ListMode && Group == null && dragged.IsLink)
                                {
                                    onCenterLink = true;
                                    if (dwellItem != c.Item) { dwellItem = c.Item; dwellSince = DateTime.UtcNow; }
                                    if ((DateTime.UtcNow - dwellSince).TotalMilliseconds >= 750) { mode = DropMode.MakeGroup; target = hit; }
                                }
                            }
                            else
                            {
                                TargetInfo ti = IconCache.GetTarget(app.FullPath(c.Item));
                                bool folder = ti != null && ti.IsFolder;
                                if (folder && cFiles != null) { mode = DropMode.CopyTo; target = hit; }
                                else if (!folder) { mode = DropMode.OpenWith; target = hit; }
                            }
                        }
                        if (mode == DropMode.Insert) index = rel < 0.5 ? hit : hit + 1;
                    }
                    else index = NearestInsert(pt);
                }
            }
            if (!onCenterLink) dwellItem = null;

            DragDropEffects eff = DragDropEffects.None;
            if (mode != DropMode.None)
            {
                if (internalDrag) eff = DragDropEffects.Move;
                else eff = Pick(e.AllowedEffect, (mode == DropMode.Insert || mode == DropMode.Into) ? DragDropEffects.Link
                    : mode == DropMode.Recycle ? DragDropEffects.Move : DragDropEffects.Copy);
                if (eff == DragDropEffects.None) mode = DropMode.None;
            }
            e.Effect = eff;
            if (mode != dropMode || index != dropIndex || target != dropTarget)
            {
                dropMode = mode; dropIndex = index; dropTarget = target;
                Invalidate();
            }

            if (mode == DropMode.Into && !ListMode)
            {
                var gi = cells[target].Item;
                if (springItem != gi) { springItem = gi; springRect = RectangleToScreen(cells[target].R); springTimer.Stop(); springTimer.Start(); }
            }
            else { springItem = null; springTimer.Stop(); }

            UpdateDropHint(mode, target, internalDrag, pt);
        }

        static DragDropEffects Pick(DragDropEffects allowed, DragDropEffects want)
        {
            if ((allowed & want) != 0) return want;
            if ((allowed & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
            if ((allowed & DragDropEffects.Link) != 0) return DragDropEffects.Link;
            return DragDropEffects.None;
        }

        internal static string AddHint(DockItem group)
        {
            return group != null ? L.T("Zu " + L.Q(group.Name) + " hinzufügen", "Add to " + L.Q(group.Name)) : L.T("Zur Leiste hinzufügen", "Add to the bar");
        }

        void UpdateDropHint(DropMode mode, int target, bool internalDrag, Point pt)
        {
            string text = null;
            DockItem t = target >= 0 && target < cells.Count ? cells[target].Item : null;
            switch (mode)
            {
                case DropMode.Into: text = L.T("In Gruppe " + L.Q(t.Name) + " legen", "Put into group " + L.Q(t.Name)); break;
                case DropMode.OpenWith: text = L.T("Öffnen mit ", "Open with ") + t.Name; break;
                case DropMode.CopyTo: text = L.T("Kopieren nach ", "Copy to ") + t.Name; break;
                case DropMode.Recycle: text = L.T("In den Papierkorb verschieben", "Move to the Recycle Bin"); break;
                case DropMode.MakeGroup: text = L.T("Gruppe bilden mit ", "Make a group with ") + t.Name; break;
                case DropMode.Insert:
                    if (!internalDrag) text = AddHint(Group);
                    break;
            }
            if (text == null)
            {
                if (lastHint != null) { app.Hint.HideHint(); lastHint = null; }
                return;
            }
            Rectangle anchor;
            if (t != null) anchor = RectangleToScreen(cells[target].R);
            else if (ListMode || Vertical) anchor = RectangleToScreen(new Rectangle(0, pt.Y, Width, 1));
            else anchor = RectangleToScreen(new Rectangle(pt.X, 0, 1, Height));
            string key = text + anchor;
            if (key == lastHint) return;
            lastHint = key;
            app.Hint.ShowAt(text, anchor, ListMode ? "right" : null);
        }
    }
}
