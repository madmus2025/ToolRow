using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ToolRow
{
    /// <summary>Spotlight-style quick launcher (global hotkey): type a few letters, press Enter.</summary>
    public class SearchForm : Form
    {
        class Result
        {
            public string Title, Sub, Icon, Glyph;
            public DockItem Item; public AppEntry Entry;
            public string Url, OpenPath, Calc;
            public ToolInfo Tool;
            public int Score;
        }

        readonly App app;
        readonly TextBox box;
        readonly ResultView view;
        List<Result> results = new List<Result>();
        int sel;
        bool menuOpen;
        const int MaxRows = 8;

        public SearchForm(App app)
        {
            this.app = app;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            Text = L.T("ToolRow-Suche", "ToolRow search");
            if (app.AppIcon != null) Icon = app.AppIcon;
            box = new TextBox { BorderStyle = BorderStyle.None, Font = app.BigFont };
            view = new ResultView(this);
            Controls.Add(box);
            Controls.Add(view);
            box.TextChanged += delegate { Requery(); };
            box.KeyDown += OnBoxKeyDown;
            Deactivate += delegate { if (!menuOpen) Hide(); };
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ClassStyle |= Native.CS_DROPSHADOW;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        int RowH { get { return app.S(46); } }
        int Pad { get { return app.S(16); } }
        int IconArea { get { return app.S(40); } }

        public void ShowSearch()
        {
            var th = app.Theme;
            BackColor = th.PopupBg;
            box.BackColor = th.PopupBg;
            box.ForeColor = th.Text;
            box.Text = "";
            Requery();
            Screen scr = Screen.FromPoint(Cursor.Position);
            Width = app.S(640);
            DoLayoutInternal();
            Rectangle wa = scr.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + wa.Height / 5);
            if (!Visible) Show();
            Native.SetCorners(Handle, 2);
            Native.SendMessageStr(box.Handle, Native.EM_SETCUEBANNER, (IntPtr)1, L.T("Programm, Verknüpfung oder App suchen …", "Search for a program, shortcut or app …"));
            Native.SetForegroundWindow(Handle);
            Activate();
            box.Focus();
            if (app.Settings.SearchApps) app.Catalog.RefreshIfOld();
        }

        /// <summary>For tools/Screenshots.cs: lays the window out for a query without showing it.</summary>
        internal void PrepareFor(string query)
        {
            var th = app.Theme;
            BackColor = th.PopupBg;
            box.BackColor = th.PopupBg;
            box.ForeColor = th.Text;
            box.Text = query;
            Requery();
            Width = app.S(640);
            DoLayoutInternal();
        }

        void DoLayoutInternal()
        {
            int x = Pad + IconArea;
            box.SetBounds(x, app.S(18), Width - x - Pad, box.PreferredHeight);
            int top = box.Bottom + app.S(14);
            int rows = Math.Max(1, Math.Min(MaxRows, results.Count));
            view.SetBounds(1, top, Width - 2, rows * RowH + app.S(8) + app.S(30));
            Height = view.Bottom + 1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var th = app.Theme;
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            using (var p = new Pen(th.Border))
            {
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
                g.DrawLine(p, 1, view.Top - 1, Width - 2, view.Top - 1);
            }
            using (var f = new Font("Segoe MDL2 Assets", 14f))
            using (var b = new SolidBrush(th.SubText))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString("", f, b, new RectangleF(Pad, box.Top, IconArea - app.S(8), box.Height), sf);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { Hide(); e.Handled = true; }
        }

        // ------------------------------------------------------------ search

        public void Requery()
        {
            string q = box.Text.Trim();
            var res = new List<Result>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var links = app.Store.AllLinks();
            if (q.Length == 0)
            {
                // most recently used first; without history the bar order (stable sort via index)
                var order = new Dictionary<DockItem, int>();
                for (int i = 0; i < links.Count; i++) order[links[i].Key] = i;
                links.Sort((a, b) =>
                {
                    int c = b.Key.LastLaunch.CompareTo(a.Key.LastLaunch);
                    if (c == 0) c = b.Key.Launches.CompareTo(a.Key.Launches);
                    return c != 0 ? c : order[a.Key].CompareTo(order[b.Key]);
                });
                int score = 10000;
                foreach (var kv in links) { res.Add(FromItem(kv.Key, kv.Value, score--)); if (res.Count >= MaxRows) break; }
            }
            else
            {
                string calc = TryCalc(q);
                if (calc != null) res.Add(new Result { Title = "= " + calc, Sub = L.T("Rechner · Enter kopiert das Ergebnis", "Calculator · Enter copies the result"), Calc = calc, Glyph = "", Score = 50000 });
                if (Regex.IsMatch(q, @"^(https?://|www\.)\S+$", RegexOptions.IgnoreCase))
                    res.Add(new Result { Title = q, Sub = L.T("Webseite öffnen", "Open website"), Url = q.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + q : q, Icon = "https://x", Score = 40000 });
                if (Regex.IsMatch(q, @"^([a-zA-Z]:\\|\\\\)"))
                    res.Add(new Result { Title = q, Sub = L.T("Pfad öffnen", "Open path"), OpenPath = q, Glyph = "", Score = 40000 });
                var toolsOnBar = new HashSet<ToolInfo>();
                foreach (var kv in links)
                {
                    ToolInfo tool = Tools.Of(kv.Key);
                    if (tool != null) toolsOnBar.Add(tool);
                    int s = Score(kv.Key.Name, q);
                    if (s <= 0 && tool != null) s = ToolScore(tool, q);
                    if (s <= 0) continue;
                    res.Add(FromItem(kv.Key, kv.Value, s + 150 + Math.Min(200, kv.Key.Launches * 10)));
                    if (kv.Key.Name != null) seen.Add(kv.Key.Name);
                }
                // the tools that are not on the bar: found all the same, Ctrl+Enter puts them there
                foreach (var tool in Tools.All)
                {
                    if (toolsOnBar.Contains(tool)) continue;
                    int s = ToolScore(tool, q);
                    if (s >= 500)       // no loose letter matches: six tools would otherwise turn up for almost anything
                        res.Add(new Result
                        {
                            Title = tool.Name, Tool = tool, Icon = tool.Path, Score = s + 100,
                            Sub = L.T("In ToolRow eingebaut · Strg+Enter = zur Leiste hinzufügen", "Built into ToolRow · Ctrl+Enter = add to the bar")
                        });
                }
                if (app.Settings.SearchApps)
                {
                    foreach (var a in app.Catalog.Items)
                    {
                        if (seen.Contains(a.Name)) continue;
                        int s = Score(a.Name, q);
                        if (s <= 0) continue;
                        res.Add(new Result { Title = a.Name, Sub = L.T("Installierte App · Strg+Enter = zur Leiste hinzufügen", "Installed app · Ctrl+Enter = add to the bar"), Entry = a, Icon = a.Path, Score = s });
                    }
                }
            }
            res.Sort((x, y) => y.Score.CompareTo(x.Score));
            if (res.Count > MaxRows) res.RemoveRange(MaxRows, res.Count - MaxRows);
            results = res;
            sel = 0;
            if (IsHandleCreated) DoLayoutInternal();
            view.Invalidate();
            Invalidate();
        }

        Result FromItem(DockItem it, DockItem grp, int score)
        {
            return new Result
            {
                Title = it.Name, Sub = L.T("In der Leiste", "On the bar") + (grp != null ? " › " + grp.Name : ""),
                Item = it, Icon = app.FullPath(it), Score = score
            };
        }

        /// <summary>
        /// A tool is found by its name and, from the third letter on, by words like "Lautstärke", "volume" or "sound"
        /// in both languages (one letter would otherwise bring up the Recycle Bin for "m", through "Mülleimer").
        /// </summary>
        static int ToolScore(ToolInfo t, string q)
        {
            int best = Score(t.Name, q);
            if (q.Trim().Length < 3) return best;
            var words = new List<string>(t.Words) { t.De, t.En };
            foreach (var w in words)
            {
                int s = Score(w, q);
                if (s >= 700 && s > best) best = s;     // only word beginnings, no loose letter matches
            }
            return best;
        }

        static int Score(string name, string q)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            string n = name.ToLowerInvariant();
            string[] toks = q.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (toks.Length == 0) return 0;
            int total = 0;
            foreach (var t in toks)
            {
                int s = Score1(n, t);
                if (s <= 0) return 0;
                total += s;
            }
            return total / toks.Length;
        }

        static int Score1(string n, string q)
        {
            if (n == q) return 1000;
            if (n.StartsWith(q, StringComparison.Ordinal)) return 900 - Math.Min(100, n.Length - q.Length);
            for (int i = 1; i < n.Length; i++)
                if (!char.IsLetterOrDigit(n[i - 1]) && char.IsLetterOrDigit(n[i]) && n.Length - i >= q.Length && string.CompareOrdinal(n, i, q, 0, q.Length) == 0)
                    return 800 - Math.Min(100, i);
            if (q.Length >= 2)
            {
                var ini = new StringBuilder();
                for (int i = 0; i < n.Length; i++)
                    if (char.IsLetterOrDigit(n[i]) && (i == 0 || !char.IsLetterOrDigit(n[i - 1]))) ini.Append(n[i]);
                if (ini.ToString().StartsWith(q, StringComparison.Ordinal)) return 700;
            }
            int idx = n.IndexOf(q, StringComparison.Ordinal);
            if (idx >= 0) return 600 - Math.Min(100, idx);
            if (q.Length >= 2)
            {
                int qi = 0, gaps = 0, last = -1;
                for (int i = 0; i < n.Length && qi < q.Length; i++)
                    if (n[i] == q[qi]) { if (last >= 0) gaps += i - last - 1; last = i; qi++; }
                if (qi == q.Length) return Math.Max(1, 300 - gaps * 10);
            }
            return 0;
        }

        static string TryCalc(string q)
        {
            if (!Regex.IsMatch(q, @"^[\d\s+\-*/().,%]+$") || !Regex.IsMatch(q, @"\d\s*[+\-*/%]\s*[\d(]")) return null;
            try
            {
                string expr = q.Replace(",", ".");
                object v = new System.Data.DataTable().Compute(expr, null);
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                if (double.IsNaN(d) || double.IsInfinity(d)) return null;
                return d.ToString("0.##########", CultureInfo.CurrentCulture);
            }
            catch { return null; }
        }

        // ------------------------------------------------------------ keys / run

        void OnBoxKeyDown(object s, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Down: MoveSel(1); break;
                case Keys.Up: MoveSel(-1); break;
                case Keys.PageDown: MoveSel(MaxRows); break;
                case Keys.PageUp: MoveSel(-MaxRows); break;
                case Keys.Enter: Run(sel, e.Shift ? "admin" : e.Control ? "add" : e.Alt ? "location" : "open"); break;
                case Keys.Escape: Hide(); break;
                default: return;
            }
            e.Handled = true;
            e.SuppressKeyPress = true;
        }

        void MoveSel(int d)
        {
            if (results.Count == 0) return;
            sel = Math.Max(0, Math.Min(results.Count - 1, sel + d));
            view.Invalidate();
        }

        void Run(int i, string how)
        {
            if (i < 0 || i >= results.Count) return;
            var r = results[i];
            if (how == "add")
            {
                if (r.Entry != null) { app.AddCatalogApp(r.Entry); box.Focus(); Requery(); }
                else if (r.Tool != null) { app.AddTool(r.Tool.NewItem()); box.Focus(); Requery(); }
                return;
            }
            Hide();
            if (r.Tool != null) { app.RunTool(r.Tool, null, Rectangle.Empty); return; }
            if (r.Calc != null) { try { Clipboard.SetText(r.Calc); } catch { } return; }
            if (r.Url != null) { app.StartProcess(new ProcessStartInfo(r.Url) { UseShellExecute = true }, r.Url); return; }
            if (r.OpenPath != null) { app.StartProcess(new ProcessStartInfo(r.OpenPath) { UseShellExecute = true }, r.OpenPath); return; }
            if (r.Item != null)
            {
                if (how == "location") app.OpenLocation(r.Item);
                else app.Launch(r.Item, how == "admin");
                return;
            }
            if (r.Entry != null)
            {
                var psi = new ProcessStartInfo(r.Entry.Path) { UseShellExecute = true };
                if (how == "admin") psi.Verb = "runas";
                app.StartProcess(psi, r.Entry.Name);
            }
        }

        void ShowRowMenu(int i, Point screenPt)
        {
            if (i < 0 || i >= results.Count) return;
            var r = results[i];
            var m = app.NewMenu();
            m.Items.Add(App.MI(L.T("Starten", "Launch"), () => Run(i, "open")));
            if (r.Item != null || r.Entry != null) m.Items.Add(App.MI(L.T("Als Administrator ausführen", "Run as administrator"), () => Run(i, "admin")));
            if (r.Entry != null) m.Items.Add(App.MI(L.T("Zur Leiste hinzufügen", "Add to the bar"), () => Run(i, "add")));
            if (r.Item != null) m.Items.Add(App.MI(L.T("Dateispeicherort öffnen", "Open file location"), () => Run(i, "location")));
            menuOpen = true;
            m.Closed += delegate { menuOpen = false; };
            m.Show(screenPt);
        }

        public void RefreshIcons() { if (Visible) view.Invalidate(); }

        // ------------------------------------------------------------ result list

        class ResultView : Control
        {
            readonly SearchForm f;
            Point lastMouse;

            public ResultView(SearchForm f)
            {
                this.f = f;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                TabStop = false;
            }

            int RowAt(Point p)
            {
                int i = (p.Y - f.app.S(4)) / f.RowH;
                return p.Y >= f.app.S(4) && i >= 0 && i < f.results.Count ? i : -1;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var app = f.app; var th = app.Theme; var g = e.Graphics;
                g.Clear(th.PopupBg);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                int rowH = f.RowH, y = app.S(4);
                using (var tb = new SolidBrush(th.Text))
                using (var sb = new SolidBrush(th.SubText))
                using (var sf = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                {
                    if (f.results.Count == 0)
                        g.DrawString(L.T("Keine Treffer", "No results"), app.UiFont, sb, new RectangleF(app.S(24), y, Width - app.S(48), rowH), sf);
                    for (int i = 0; i < f.results.Count; i++)
                    {
                        var r = f.results[i];
                        var rr = new Rectangle(app.S(8), y, Width - app.S(16), rowH);
                        if (i == f.sel) Theme.FillRound(g, rr, Color.FromArgb(th.Dark ? 75 : 45, th.Accent), app.S(6));
                        int px = app.S(32);
                        var ir = new Rectangle(rr.X + app.S(10), rr.Y + (rowH - px) / 2, px, px);
                        Bitmap b = r.Icon != null ? IconCache.Get(r.Icon, px) : null;
                        if (b != null) ItemPanel.DrawBitmap(g, b, ir);
                        else if (r.Glyph != null)
                        {
                            Theme.FillRound(g, ir, Color.FromArgb(40, th.Text), app.S(6));
                            using (var gf = new Font("Segoe MDL2 Assets", 13f))
                            using (var c = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                                g.DrawString(r.Glyph, gf, tb, ir, c);
                        }
                        else ItemPanel.DrawPlaceholder(g, th, r.Title, ir);
                        float tx = ir.Right + app.S(12), tw = rr.Right - tx - app.S(10);
                        g.DrawString(r.Title ?? "", app.TitleFont, tb, new RectangleF(tx, rr.Y + app.S(3), tw, rowH / 2f), sf);
                        g.DrawString(r.Sub ?? "", app.SmallFont, sb, new RectangleF(tx, rr.Y + rowH / 2f - app.S(1), tw, rowH / 2f - app.S(4)), sf);
                        y += rowH;
                    }
                    string foot = L.T("↵ Starten     ⇧+↵ Als Admin     Strg+↵ Zur Leiste     Alt+↵ Speicherort     Esc Schließen",
                                      "↵ Launch     ⇧+↵ As admin     Ctrl+↵ Add to bar     Alt+↵ Location     Esc Close");
                    using (var c = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
                        g.DrawString(foot, app.SmallFont, sb, new RectangleF(app.S(8), Height - app.S(30), Width - app.S(16), app.S(26)), c);
                }
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (e.Location == lastMouse) return;
                lastMouse = e.Location;
                int i = RowAt(e.Location);
                if (i >= 0 && i != f.sel) { f.sel = i; Invalidate(); }
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                int i = RowAt(e.Location);
                if (i < 0) return;
                if (e.Button == MouseButtons.Left)
                {
                    Keys m = ModifierKeys;
                    f.Run(i, (m & Keys.Shift) != 0 ? "admin" : (m & Keys.Control) != 0 ? "add" : "open");
                }
                else if (e.Button == MouseButtons.Right) f.ShowRowMenu(i, PointToScreen(e.Location));
            }
        }
    }
}
