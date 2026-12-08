using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ToolRow
{
    public class Theme
    {
        public bool Dark;
        public Color Bg, PopupBg, Hover, Press, HoverSolid, Accent, AccentText, Text, SubText, Border, Sep, TileBg;
        public uint GlassTint;

        public static Theme Create(string mode)
        {
            bool dark = mode == "dark" || (mode != "light" && !SystemLight());
            var t = new Theme();
            t.Dark = dark;
            t.Accent = AccentColor();
            if (dark)
            {
                t.Bg = Color.FromArgb(28, 28, 28); t.PopupBg = Color.FromArgb(38, 38, 38);
                t.Hover = Color.FromArgb(48, 255, 255, 255); t.Press = Color.FromArgb(85, 255, 255, 255);
                t.HoverSolid = Color.FromArgb(62, 62, 62);
                t.Text = Color.FromArgb(242, 242, 242); t.SubText = Color.FromArgb(158, 158, 158);
                t.Border = Color.FromArgb(68, 68, 68); t.Sep = Color.FromArgb(95, 255, 255, 255); t.TileBg = Color.FromArgb(42, 255, 255, 255);
                t.GlassTint = 0xB8141414;
                t.AccentText = Blend(t.Accent, Color.White, 0.45f);
            }
            else
            {
                t.Bg = Color.FromArgb(236, 236, 236); t.PopupBg = Color.FromArgb(249, 249, 249);
                t.Hover = Color.FromArgb(28, 0, 0, 0); t.Press = Color.FromArgb(56, 0, 0, 0);
                t.HoverSolid = Color.FromArgb(224, 224, 224);
                t.Text = Color.FromArgb(24, 24, 24); t.SubText = Color.FromArgb(100, 100, 100);
                t.Border = Color.FromArgb(206, 206, 206); t.Sep = Color.FromArgb(80, 0, 0, 0); t.TileBg = Color.FromArgb(26, 0, 0, 0);
                t.GlassTint = 0xB8F3F3F3;
                t.AccentText = Blend(t.Accent, Color.Black, 0.15f);
            }
            return t;
        }

        static Color Blend(Color a, Color b, float f)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * f), (int)(a.G + (b.G - a.G) * f), (int)(a.B + (b.B - a.B) * f));
        }

        static bool SystemLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                    return v is int && (int)v == 1;
                }
            }
            catch { return false; }
        }

        static Color AccentColor()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    object v = k == null ? null : k.GetValue("AccentColor");
                    if (v is int) { int c = (int)v; return Color.FromArgb(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF); }
                }
            }
            catch { }
            return Color.FromArgb(0, 120, 215);
        }

        public static GraphicsPath RoundRect(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Rectangle r, Color c, int rad)
        {
            using (var p = RoundRect(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }
    }

    class MenuColors : ProfessionalColorTable
    {
        readonly Theme t;
        public MenuColors(Theme t) { this.t = t; UseSystemColors = false; }
        public override Color ToolStripDropDownBackground { get { return t.PopupBg; } }
        public override Color ImageMarginGradientBegin { get { return t.PopupBg; } }
        public override Color ImageMarginGradientMiddle { get { return t.PopupBg; } }
        public override Color ImageMarginGradientEnd { get { return t.PopupBg; } }
        public override Color MenuBorder { get { return t.Border; } }
        public override Color MenuItemBorder { get { return t.HoverSolid; } }
        public override Color MenuItemSelected { get { return t.HoverSolid; } }
        public override Color MenuItemSelectedGradientBegin { get { return t.HoverSolid; } }
        public override Color MenuItemSelectedGradientEnd { get { return t.HoverSolid; } }
        public override Color MenuItemPressedGradientBegin { get { return t.HoverSolid; } }
        public override Color MenuItemPressedGradientMiddle { get { return t.HoverSolid; } }
        public override Color MenuItemPressedGradientEnd { get { return t.HoverSolid; } }
        public override Color SeparatorDark { get { return t.Border; } }
        public override Color SeparatorLight { get { return t.Border; } }
        public override Color CheckBackground { get { return t.HoverSolid; } }
        public override Color CheckSelectedBackground { get { return t.HoverSolid; } }
        public override Color CheckPressedBackground { get { return t.HoverSolid; } }
    }

    class MenuRenderer : ToolStripProfessionalRenderer
    {
        readonly Theme t;
        public MenuRenderer(Theme t) : base(new MenuColors(t)) { this.t = t; RoundedEdges = false; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? t.Text : t.SubText;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = t.Text;
            base.OnRenderArrow(e);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            using (var pen = new Pen(t.Text, Math.Max(1.5f, r.Height / 9f)))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.DrawLines(pen, new[] {
                    new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.52f),
                    new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.72f),
                    new PointF(r.X + r.Width * 0.78f, r.Y + r.Height * 0.30f) });
            }
        }
    }

    public class TargetInfo { public string Target, Args, WorkDir; public bool IsFolder, IsExe; }

    /// <summary>Loads icons and shortcut targets on a background STA thread.</summary>
    public static class IconCache
    {
        class Req { public string Key, Path; public int Px; public bool Target; }

        static readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, TargetInfo> targets = new Dictionary<string, TargetInfo>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly BlockingCollection<Req> queue = new BlockingCollection<Req>();
        static readonly object sync = new object();
        static Control ui;
        static bool notifyQueued;
        public static event EventHandler Updated;

        public static void Init(Control uiControl)
        {
            ui = uiControl;
            var t = new Thread(Worker) { IsBackground = true, Name = "ToolRow.Icons" };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        public static Bitmap Get(string path, int px)
        {
            if (string.IsNullOrEmpty(path) || px <= 0) return null;
            if (Tools.IsTool(path)) return Tools.Icon(path, px);
            string key = px + "|" + path;
            lock (sync)
            {
                Bitmap b;
                if (icons.TryGetValue(key, out b)) return b;
                if (pending.Add(key)) queue.Add(new Req { Key = key, Path = path, Px = px });
            }
            return null;
        }

        /// <summary>Puts a ready icon into the cache (tools/Screenshots.cs uses it for its neutral demo icons).</summary>
        internal static void Put(string path, int px, Bitmap bmp)
        {
            lock (sync) icons[px + "|" + path] = bmp;
        }

        public static TargetInfo GetTarget(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string key = "T|" + path;
            lock (sync)
            {
                TargetInfo t;
                if (targets.TryGetValue(key, out t)) return t;
                if (pending.Add(key)) queue.Add(new Req { Key = key, Path = path, Target = true });
            }
            return null;
        }

        public static void Forget(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (sync)
            {
                var keys = new List<string>();
                foreach (var k in icons.Keys) if (k.EndsWith("|" + path, StringComparison.OrdinalIgnoreCase)) keys.Add(k);
                foreach (var k in keys) icons.Remove(k);
                targets.Remove("T|" + path);
            }
        }

        public static TargetInfo ResolveNow(string path)
        {
            var t = Resolve(path);
            lock (sync) targets["T|" + path] = t;
            return t;
        }

        static TargetInfo Resolve(string path)
        {
            var ti = new TargetInfo { Target = path };
            if (Shell.IsUrl(path) || Shell.IsShellPath(path)) return ti;
            string t = path;
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                LinkInfo li = Shell.ReadLink(path);
                if (li != null && !string.IsNullOrEmpty(li.Target)) { t = li.Target; ti.Args = li.Args; ti.WorkDir = li.WorkDir; }
                else t = null;
            }
            ti.Target = t;
            if (t != null)
            {
                try { ti.IsFolder = Directory.Exists(t); } catch { }
                string ext = "";
                try { ext = (Path.GetExtension(t) ?? "").ToLowerInvariant(); } catch { }
                ti.IsExe = ext == ".exe" || ext == ".bat" || ext == ".cmd" || ext == ".com";
            }
            return ti;
        }

        static void Worker()
        {
            foreach (var r in queue.GetConsumingEnumerable())
            {
                if (r.Target)
                {
                    TargetInfo ti = null;
                    try { ti = Resolve(r.Path); } catch { }
                    lock (sync) { targets[r.Key] = ti ?? new TargetInfo { Target = r.Path }; pending.Remove(r.Key); }
                }
                else
                {
                    Bitmap b = null;
                    try { b = Shell.LoadIcon(r.Path, r.Px); } catch { }
                    lock (sync) { icons[r.Key] = b; pending.Remove(r.Key); }
                    Notify();
                }
            }
        }

        static void Notify()
        {
            lock (sync) { if (notifyQueued) return; notifyQueued = true; }
            try
            {
                ui.BeginInvoke(new Action(() =>
                {
                    lock (sync) notifyQueued = false;
                    var h = Updated;
                    if (h != null) h(null, EventArgs.Empty);
                }));
            }
            catch { lock (sync) notifyQueued = false; }
        }
    }

    public class AppEntry { public string Name; public string Path; }

    /// <summary>All installed apps (desktop + Store apps) from the shell's Apps folder, for the search.</summary>
    public class AppCatalog
    {
        public List<AppEntry> Items = new List<AppEntry>();
        DateTime loaded = DateTime.MinValue;
        bool loading;
        readonly Control ui;
        static readonly Regex Junk = new Regex(@"(uninstall|deinstall|entfernen|readme|liesmich|release ?notes|website|homepage|^help\b|hilfe$|documentation|dokumentation|handbuch|manual)", RegexOptions.IgnoreCase);

        public AppCatalog(Control ui) { this.ui = ui; }

        public void RefreshIfOld()
        {
            if (loading || (DateTime.Now - loaded).TotalMinutes < 10) return;
            loading = true;
            var t = new Thread(() =>
            {
                List<AppEntry> list = null;
                try { list = Load(); } catch { }
                try
                {
                    ui.BeginInvoke(new Action(() =>
                    {
                        if (list != null && list.Count > 0) { Items = list; loaded = DateTime.Now; }
                        loading = false;
                    }));
                }
                catch { loading = false; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        static List<AppEntry> Load()
        {
            var list = new List<AppEntry>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                dynamic shell = Activator.CreateInstance(t);
                dynamic folder = shell.NameSpace("shell:::{4234d49b-0245-4df3-b780-3893943456e1}");
                if (folder != null)
                {
                    foreach (dynamic item in folder.Items())
                    {
                        string name = item.Name;
                        string id = item.Path;
                        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(id) || Junk.IsMatch(name) || !seen.Add(name)) continue;
                        list.Add(new AppEntry { Name = name, Path = "shell:AppsFolder\\" + id });
                    }
                }
            }
            catch { }
            if (list.Count == 0)
            {
                foreach (var root in new[] {
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu) })
                {
                    try
                    {
                        foreach (var f in Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
                        {
                            string name = Path.GetFileNameWithoutExtension(f);
                            if (Junk.IsMatch(name) || !seen.Add(name)) continue;
                            list.Add(new AppEntry { Name = name, Path = f });
                        }
                    }
                    catch { }
                }
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }
    }
}
