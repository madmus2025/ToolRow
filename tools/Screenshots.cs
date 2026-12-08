using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ToolRow
{
    /// <summary>
    /// Makes the README screenshots without touching the real screen: a neutral Windows 11 style
    /// desktop (own wallpaper, own icons, a drawn taskbar) with ToolRow rendered by its real drawing
    /// code. Built and run by tools\make-screenshots.ps1, compiled together with src\*.cs.
    /// </summary>
    static class ScreenshotTool
    {
        const int DeskW = 1280, DeskH = 720;   // logical size of the demo desktop

        class DemoApp
        {
            public string Name, Glyph; public Color C1, C2;
            public DemoApp(string name, string glyph, int c1, int c2)
            {
                Name = name; Glyph = glyph; C1 = Color.FromArgb(c1 | unchecked((int)0xFF000000)); C2 = Color.FromArgb(c2 | unchecked((int)0xFF000000));
            }
        }

        // neutral demo apps: own tiles with Segoe MDL2 Assets glyphs
        static readonly DemoApp[] Apps =
        {
            new DemoApp("Files", "\uE8B7", 0xFFCF4D, 0xF2A20C),
            new DemoApp("Downloads", "\uE896", 0x35D6C1, 0x0E8C7E),
            new DemoApp("Cloud Drive", "\uE753", 0x6AB0FF, 0x2563EB),
            new DemoApp("Browser", "\uE774", 0x4CB4FF, 0x0A5FD0),
            new DemoApp("Mail", "\uE715", 0x38BDF8, 0x0369A1),
            new DemoApp("Chat", "\uE8BD", 0x4ADE80, 0x15803D),
            new DemoApp("Calendar", "\uE787", 0xFF7A7A, 0xD7263D),
            new DemoApp("Notes", "\uE70B", 0xFFD54F, 0xE69500),
            new DemoApp("Writer", "\uE8A5", 0x5B9BFF, 0x1D4ED8),
            new DemoApp("Calculator", "\uE8EF", 0x7C8BA1, 0x3B4657),
            new DemoApp("Code", "\uE943", 0x818CF8, 0x4338CA),
            new DemoApp("Terminal", "\uE756", 0x4B4B4B, 0x161616),
            new DemoApp("Photos", "\uE91B", 0xF472B6, 0x9D4EDD),
            new DemoApp("Music", "\uE8D6", 0xFF8F5A, 0xE5484D),
            new DemoApp("Video", "\uE714", 0xA78BFA, 0x6D28D9),
            new DemoApp("Podcasts", "\uE720", 0xE879F9, 0xA21CAF),
            new DemoApp("Paint", "\uE790", 0x2DD4E8, 0x0E7490),
            new DemoApp("Maps", "\uE707", 0x5EE08F, 0x0F9D58),
            new DemoApp("Weather", "\uE706", 0xFFC24B, 0xF07B12),
            new DemoApp("Games", "\uE7FC", 0xA3E635, 0x4D7C0F),
            new DemoApp("Shop", "\uE719", 0x7DA2FF, 0x5B4BDB),
            new DemoApp("Vault", "\uE72E", 0x3FA7A0, 0x14524E),
            new DemoApp("Settings", "\uE713", 0xA3ABB8, 0x4B5563),
            new DemoApp("Recorder", "\uE720", 0xFF6FA6, 0xD6246E),
        };

        static App app;
        static string outDir;

        static int S(int v) { return app.S(v); }

        [STAThread]
        static int Main(string[] args)
        {
            try
            {
                outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "screenshots");
                Directory.CreateDirectory(outDir);
                Setup();
                Hero();
                KindsShot();
                DragAndDrop();
                GroupPopupShot();
                SearchShot();
                Position("top", "center", true, "pos-top.png");
                Position("left", "start", true, "pos-left.png");
                Position("right", "start", false, "pos-right.png");
                Position("float", "start", false, "pos-float.png");
                MultiMonitor();
                SettingsShot();
                MixerShot(true, "mixer.png");
                BrightnessShot(true, "brightness.png");
                if (args.Length > 1 && args[1] == "review")
                {
                    MixerShot(false, "mixer-light.png");
                    BrightnessShot(false, "brightness-light.png");
                    ToolIconSheet();
                }
                Console.WriteLine("OK: " + outDir);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        // ================================================================= setup

        static void Setup()
        {
            L.Apply("en");
            app = new App();
            App.Current = app;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) app.ScaleF = g.DpiX / 96f;
            app.UiFont = new Font("Segoe UI", 9.5f);
            app.UiFontBold = new Font("Segoe UI Semibold", 9.5f);
            app.TitleFont = new Font("Segoe UI Semibold", 10.5f);
            app.SmallFont = new Font("Segoe UI", 8.5f);
            app.BigFont = new Font("Segoe UI", 15.75f);
            app.Ui = new Control();
            IntPtr force = app.Ui.Handle;

            app.Store = new Store();      // portable.txt next to the tool: its own data folder, never the real one
            app.Store.LoadSettings();
            var s = app.Settings;
            s.IconSize = 24; s.Glass = true; s.SearchApps = false; s.Language = "en"; s.Edge = "bottom";
            app.Store.Items = DemoItems();

            int[] sizes = { 16, 20, 24, 32, 40, 48 };
            foreach (var a in Apps)
                foreach (int z in sizes) IconCache.Put(PathOf(a.Name), S(z), MakeIcon(a, S(z)));
            foreach (var k in Kinds)
                foreach (int z in sizes) IconCache.Put(k[1], S(z), MakeKindIcon(k[2], S(z)));
            SetTheme(true);
        }

        static string PathOf(string name) { return @"C:\Demo\" + name + ".exe"; }

        static DemoApp Find(string name)
        {
            foreach (var a in Apps) if (a.Name == name) return a;
            throw new ArgumentException(name);
        }

        static DockItem Link(string name) { return new DockItem { Name = name, Path = PathOf(name) }; }
        static DockItem Sep() { return new DockItem { Kind = DockItem.KSep }; }

        // not only programs: a drive, a folder, a document and a website (name, path, icon)
        static readonly string[][] Kinds =
        {
            new[] { "Data (D:)", @"D:\", "drive" },
            new[] { "Documents", @"C:\Users\Demo\Documents", "folder" },
            new[] { "Budget.xlsx", @"C:\Users\Demo\Documents\Budget.xlsx", "sheet" },
            new[] { "example.com", "https://example.com", "web" },
        };

        static DockItem KindItem(string name)
        {
            foreach (var k in Kinds) if (k[0] == name) return new DockItem { Name = k[0], Path = k[1] };
            throw new ArgumentException(name);
        }

        static List<DockItem> DemoItems()
        {
            var media = new DockItem
            {
                Kind = DockItem.KGroup, Name = "Media",
                Children = new List<DockItem> { Link("Photos"), Link("Music"), Link("Video"), Link("Podcasts") }
            };
            return new List<DockItem>
            {
                KindItem("Data (D:)"), KindItem("Documents"), KindItem("Budget.xlsx"), Sep(),
                Link("Browser"), KindItem("example.com"), Link("Mail"), Link("Chat"), Link("Calendar"), Link("Notes"), Link("Writer"), Link("Calculator"), Sep(),
                Link("Code"), Link("Terminal"), media,
                Link("Paint"), Link("Maps"), Link("Weather"), Link("Games"), Tools.NewMixer(), Tools.Brightness.NewItem(), Link("Settings"),
            };
        }

        static int IndexOf(string name)
        {
            var items = app.Store.Items;
            for (int i = 0; i < items.Count; i++) if (items[i].Name == name) return i;
            throw new ArgumentException(name);
        }

        static void SetTheme(bool dark)
        {
            var t = Theme.Create(dark ? "dark" : "light");
            t.Accent = Color.FromArgb(0, 120, 212);                 // the Windows default accent, not the user's
            t.AccentText = dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 95, 184);
            app.Theme = t;
            app.Settings.Theme = dark ? "dark" : "light";
        }

        // ================================================================= the pictures

        static void Hero()
        {
            SetTheme(true);
            var d = NewDesk(true, 0, true);
            int hover = IndexOf("Calendar");
            Rectangle bar;
            var p = DrawDock(d, "bottom", hover, -1, out bar);
            Rectangle cell = Offset(p.CellBounds(hover), bar.Location);
            DrawHint(d, ItemPanel.HoverText(app.Store.Items[hover]), cell, "above");
            Save(d.Canvas, "hero.png");
            d.Dispose();
        }

        /// <summary>Close-up of the start of the bar: a drive, a folder, a document and a website next to the programs.</summary>
        static void KindsShot()
        {
            SetTheme(true);
            var d = NewDesk(true, 0, true);
            int hover = IndexOf("Data (D:)");
            Rectangle bar;
            var p = DrawDock(d, "bottom", hover, -1, out bar);
            Rectangle cell = Offset(p.CellBounds(hover), bar.Location);
            DrawHint(d, ItemPanel.HoverText(app.Store.Items[hover]), cell, "above");
            Rectangle last = Offset(p.CellBounds(IndexOf("Calculator")), bar.Location);
            int top = cell.Top - S(52);
            Crop(d.Canvas, new Rectangle(bar.Left, top, last.Right + S(10) - bar.Left, bar.Bottom + S(8) - top), "kinds.png");
            d.Dispose();
        }

        static void DragAndDrop()
        {
            SetTheme(true);
            var d = NewDesk(true, 0, true);
            int at = IndexOf("Writer");
            Rectangle bar;
            var p = DrawDock(d, "bottom", -1, at, out bar);
            Rectangle cell = Offset(p.CellBounds(at), bar.Location);
            int mx = cell.Left, my = cell.Top + cell.Height / 2;
            // the dragged folder (a semi-transparent ghost, as Windows shows it) and the mouse pointer
            int gs = S(32);
            using (var ghost = MakeKindIcon("folder", gs))
            {
                var cm = new ColorMatrix { Matrix33 = 0.75f };
                using (var ia = new ImageAttributes())
                {
                    ia.SetColorMatrix(cm);
                    d.G.DrawImage(ghost, new Rectangle(mx - gs / 2 + S(10), my - gs / 2 + S(6), gs, gs), 0, 0, gs, gs, GraphicsUnit.Pixel, ia);
                }
            }
            DrawCursor(d.G, mx, my);
            DrawHint(d, ItemPanel.AddHint(null), new Rectangle(mx - 1, cell.Top, 2, cell.Height), "above");
            Crop(d.Canvas, new Rectangle(mx - S(330), bar.Top - S(70), S(660), d.H - (bar.Top - S(70))), "drag-drop.png");
            d.Dispose();
        }

        static void GroupPopupShot()
        {
            SetTheme(true);
            var d = NewDesk(true, 0, true);
            int gi = IndexOf("Media");
            Rectangle bar;
            var p = DrawDock(d, "bottom", gi, -1, out bar);
            Rectangle anchor = Offset(p.CellBounds(gi), bar.Location);
            var group = app.Store.Items[gi];
            var list = new ItemPanel(app) { ListMode = true, Group = group, Source = () => group.Children };
            Size s = list.MeasureList();
            list.Size = s;
            var r = new Rectangle(anchor.Left + (anchor.Width - s.Width) / 2, anchor.Top - S(6) - s.Height, s.Width, s.Height);
            using (var bmp = list.RenderFrame(1, -1)) DrawWindow(d.G, bmp, r, S(8), true);
            Crop(d.Canvas, new Rectangle(r.Left - S(150), r.Top - S(24), r.Width + S(300), d.H - (r.Top - S(24))), "group.png");
            d.Dispose();
        }

        static void SearchShot()
        {
            SetTheme(true);
            var d = NewDesk(true, 0, true);
            Rectangle bar;
            DrawDock(d, "bottom", -1, -1, out bar);
            Rectangle wa = new Rectangle(0, 0, d.W, bar.Top);
            using (var f = new SearchForm(app))
            {
                CreateHandles(f);
                f.PrepareFor("m");
                f.PerformLayout();
                using (var bmp = new Bitmap(f.Width, f.Height, PixelFormat.Format32bppArgb))
                {
                    f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                    var r = new Rectangle(wa.Left + (wa.Width - f.Width) / 2, wa.Top + wa.Height / 5, f.Width, f.Height);
                    DrawWindow(d.G, bmp, r, S(8), true);
                }
            }
            Save(d.Canvas, "search.png");
            d.Dispose();
        }

        /// <summary>The volume mixer open above its icon in the bar, with demo programs.</summary>
        static void MixerShot(bool dark, string file)
        {
            SetTheme(dark);
            var d = NewDesk(dark, 0, true);
            int mi = IndexOf(Tools.MixerName);
            Rectangle bar;
            var p = DrawDock(d, "bottom", mi, -1, out bar);
            Rectangle anchor = Offset(p.CellBounds(mi), bar.Location);
            var apps = new List<KeyValuePair<AudioApp, float>>
            {
                new KeyValuePair<AudioApp, float>(new AudioApp { Key = "system", Name = "System sounds", System = true, Volume = 1f }, 0f),
                new KeyValuePair<AudioApp, float>(new AudioApp { Key = "b", Name = "Browser", ExePath = PathOf("Browser"), Volume = 0.8f }, 0.55f),
                new KeyValuePair<AudioApp, float>(new AudioApp { Key = "c", Name = "Chat", ExePath = PathOf("Chat"), Volume = 1f, Mute = true }, 0f),
                new KeyValuePair<AudioApp, float>(new AudioApp { Key = "g", Name = "Games", ExePath = PathOf("Games"), Volume = 0.4f }, 0f),
                new KeyValuePair<AudioApp, float>(new AudioApp { Key = "m", Name = "Music", ExePath = PathOf("Music"), Volume = 0.66f }, 0.8f),
            };
            using (var view = new MixerView(app))
            {
                view.SetDemo("Speakers (High Definition Audio)", 1, 0.58f, 0.7f, apps);
                Size s = view.Measure();
                view.Size = s;
                var r = new Rectangle(anchor.Left + (anchor.Width - s.Width) / 2, anchor.Top - S(6) - s.Height, s.Width, s.Height);
                r.X = Math.Min(r.X, d.W - s.Width - S(8));
                using (var frame = view.RenderFrame(true, "track", 4)) DrawFlyout(d, frame, r, dark);
                Crop(d.Canvas, new Rectangle(r.Left - S(120), r.Top - S(24), r.Width + S(240), d.H - (r.Top - S(24))), file);
            }
            d.Dispose();
        }

        /// <summary>The screen brightness open above its icon: three demo screens and the night light.</summary>
        static void BrightnessShot(bool dark, string file)
        {
            SetTheme(dark);
            var d = NewDesk(dark, 0, true);
            int bi = IndexOf(Tools.Brightness.Name);
            Rectangle bar;
            var p = DrawDock(d, "bottom", bi, -1, out bar);
            Rectangle anchor = Offset(p.CellBounds(bi), bar.Location);
            var screens = new List<MonitorInfo>
            {
                // what Displays.ReadAll names them: two screens of the same model told apart by where they stand
                new MonitorInfo { Device = "1", Name = "Monitor 27\"", Detail = "left", Brightness = 60 },
                new MonitorInfo { Device = "2", Name = "Monitor 27\"", Detail = "right  ·  Main display", Primary = true, Brightness = 75 },
                new MonitorInfo { Device = "3", Name = "TV", Brightness = -1 },
            };
            using (var view = new BrightnessView(app))
            {
                view.SetDemo(screens, true);
                Size s = view.Measure();
                view.Size = s;
                var r = new Rectangle(anchor.Left + (anchor.Width - s.Width) / 2, anchor.Top - S(6) - s.Height, s.Width, s.Height);
                r.X = Math.Min(r.X, d.W - s.Width - S(8));
                using (var frame = view.RenderFrame(true, "track", 1)) DrawFlyout(d, frame, r, dark);
                Crop(d.Canvas, new Rectangle(r.Left - S(120), r.Top - S(24), r.Width + S(240), d.H - (r.Top - S(24))), file);
            }
            d.Dispose();
        }

        /// <summary>A tool popup on the desktop: shadow, acrylic, its picture and the thin border.</summary>
        static void DrawFlyout(Desk d, Bitmap frame, Rectangle r, bool dark)
        {
            int rad = S(8);
            Shadow(d.G, r, rad);
            using (var path = Theme.RoundRect(r, rad))
            {
                var old = d.G.Clip;
                d.G.SetClip(path);
                Acrylic(d, r, GlassColor());
                d.G.DrawImage(frame, r);
                d.G.Clip = old;
                using (var pen = new Pen(dark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(205, 205, 205))) d.G.DrawPath(pen, path);
            }
        }

        /// <summary>
        /// For checking the tool icons: every state at the bar sizes, on dark and light. Columns: the mixer
        /// (0-3 waves, muted), the microphone (on, muted, none), brightness, night light (off, on, unavailable), show desktop.
        /// </summary>
        static void ToolIconSheet()
        {
            int[] sizes = { 16, 20, 24, 32, 48 };
            const int cols = 13;
            int cell = S(56), w = cell * cols, h = cell * sizes.Length;
            using (var bmp = new Bitmap(w * 2, h, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(32, 32, 32));
                    using (var b = new SolidBrush(Color.FromArgb(238, 238, 238))) g.FillRectangle(b, w, 0, w, h);
                    for (int side = 0; side < 2; side++)
                        for (int i = 0; i < sizes.Length; i++)
                            for (int st = 0; st < cols; st++)
                            {
                                int px = S(sizes[i]);
                                Bitmap ic = st < 5 ? Tools.MixerIcon(px, st < 4 ? st : 3, st == 4)
                                          : st < 8 ? Tools.MicIcon(px, st == 5 ? 0 : st == 6 ? 1 : -1)
                                          : st == 8 ? Tools.SunIcon(px)
                                          : st < 12 ? Tools.MoonIcon(px, st == 9 ? 0 : st == 10 ? 1 : -1)
                                          : Tools.DesktopIcon(px);
                                using (ic) g.DrawImage(ic, side * w + st * cell + (cell - px) / 2, i * cell + (cell - px) / 2, px, px);
                            }
                }
                Save(bmp, "tool-icons.png");
            }
        }

        static void Position(string edge, string align, bool dark, string file)
        {
            SetTheme(dark);
            app.Settings.Edge = edge;
            curAlign = align;
            var d = NewDesk(dark, edge == "float" ? 2 : edge == "right" ? 1 : 0, true);
            int hover = edge == "left" ? IndexOf("Mail") : -1;
            Rectangle bar;
            var p = DrawDock(d, edge, hover, -1, out bar);
            if (hover >= 0) DrawHint(d, ItemPanel.HoverText(app.Store.Items[hover]), Offset(p.CellBounds(hover), bar.Location), "right");
            using (var half = Scaled(d.Canvas, 0.5f)) Save(half, file);
            app.Settings.Edge = "bottom";
            curAlign = "start";
            d.Dispose();
        }

        static string curAlign = "start";   // the alignment DrawDock gives the bar

        static void MultiMonitor()
        {
            SetTheme(true);
            const float k = 0.5f;
            int w = S(DeskW), h = S(DeskH);
            using (var wide = Wallpaper(w * 3, h, true, 3))
            {
                var shots = new Bitmap[3];
                for (int m = 0; m < 3; m++)
                {
                    var d = NewDesk(true, -1, m == 1, wide.Clone(new Rectangle(m * w, 0, w, h), PixelFormat.Format32bppArgb));
                    if (m == 0)
                    {
                        app.Settings.Edge = "left";
                        Rectangle bar;
                        DrawDock(d, "left", -1, -1, out bar);
                        app.Settings.Edge = "bottom";
                    }
                    shots[m] = Scaled(d.Canvas, k);
                    d.Dispose();
                }
                int sw = shots[0].Width, sh = shots[0].Height, bez = S(9), gap = S(14), stand = S(34);
                int tw = 3 * (sw + 2 * bez) + 2 * gap, th = sh + 2 * bez + stand;
                using (var canvas = new Bitmap(tw, th, PixelFormat.Format32bppArgb))
                using (var g = Graphics.FromImage(canvas))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    for (int m = 0; m < 3; m++)
                    {
                        int x = m * (sw + 2 * bez + gap);
                        var frame = new Rectangle(x, 0, sw + 2 * bez, sh + 2 * bez);
                        // stand
                        using (var sb = new SolidBrush(Color.FromArgb(58, 60, 66)))
                        {
                            g.FillRectangle(sb, frame.Left + frame.Width / 2 - S(26), frame.Bottom, S(52), stand - S(10));
                            Theme.FillRound(g, new Rectangle(frame.Left + frame.Width / 2 - S(80), th - S(12), S(160), S(12)), Color.FromArgb(58, 60, 66), S(5));
                        }
                        Theme.FillRound(g, frame, Color.FromArgb(26, 27, 30), S(10));
                        g.DrawImage(shots[m], new Rectangle(x + bez, bez, sw, sh));
                        shots[m].Dispose();
                    }
                    Save(canvas, "multi-monitor.png");
                }
            }
        }

        static void SettingsShot()
        {
            SetTheme(false);
            using (var f = new SettingsForm(app))
            {
                // never show the real paths of the machine that made the picture
                var tb = (TextBox)typeof(SettingsForm).GetField("tbData", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                tb.Text = @"C:\Users\you\AppData\Roaming\ToolRow";
                var table = (Control)typeof(DialogBase).GetField("table", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                var bg = Color.FromArgb(243, 243, 243);
                f.BackColor = bg; table.BackColor = bg;
                CreateHandles(f);
                f.PerformLayout();
                table.PerformLayout();
                Size cs = table.PreferredSize;
                table.Size = cs;
                int titleH = S(32);
                // the start-with-Windows box reads this PC's registry; the picture shows it ticked
                var auto = (CheckBox)typeof(SettingsForm).GetField("chkAutostart", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                auto.Checked = true;
                using (var client = new Bitmap(cs.Width, cs.Height, PixelFormat.Format32bppArgb))
                using (var win = new Bitmap(cs.Width, cs.Height + titleH, PixelFormat.Format24bppRgb))
                {
                    table.DrawToBitmap(client, new Rectangle(0, 0, cs.Width, cs.Height));
                    win.SetResolution(96f * app.ScaleF, 96f * app.ScaleF);
                    using (var g = Graphics.FromImage(win))
                    {
                        g.Clear(bg);
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;   // like the labels the controls printed
                        g.DrawImage(client, new Rectangle(0, titleH, cs.Width, cs.Height));
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        Win11Controls(g, table, new Point(0, titleH), bg);
                        g.SmoothingMode = SmoothingMode.None;
                        // a Windows 11 title bar
                        int ico = S(16);
                        using (var appIcon = MakeLogo(ico)) g.DrawImage(appIcon, new Rectangle(S(12), (titleH - ico) / 2, ico, ico));
                        using (var tf = new Font("Segoe UI", 9f))
                            Txt(g, f.Text, tf, new Rectangle(S(36), 0, cs.Width, titleH), Color.FromArgb(28, 28, 28), false);
                        using (var gf = new Font("Segoe MDL2 Assets", 7.5f))
                            TextRenderer.DrawText(g, "\uE8BB", gf, new Rectangle(cs.Width - S(46), 0, S(46), titleH), Color.FromArgb(28, 28, 28),
                                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                    }
                    int pad = S(28);
                    using (var canvas = new Bitmap(win.Width + 2 * pad, win.Height + 2 * pad, PixelFormat.Format32bppArgb))
                    using (var g = Graphics.FromImage(canvas))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        DrawWindow(g, win, new Rectangle(pad, pad - S(4), win.Width, win.Height), S(8), false, Color.FromArgb(200, 200, 200));
                        Save(canvas, "settings.png");
                    }
                }
            }
            SetTheme(true);
        }

        /// <summary>
        /// Paints the dialog's controls over in the Windows 11 style. A hidden DropDownList combo box prints itself
        /// without its text, and the classic buttons look like Windows 10.
        /// </summary>
        static void Win11Controls(Graphics g, Control parent, Point origin, Color bg)
        {
            foreach (Control k in parent.Controls)
            {
                var r = new Rectangle(origin.X + k.Left, origin.Y + k.Top, k.Width, k.Height);
                var cb = k as ComboBox;
                var btn = k as Button;
                var chk = k as CheckBox;
                if (cb != null)
                {
                    string text = cb.SelectedItem != null ? cb.SelectedItem.ToString() : "";
                    if (cb.Items.Count > 0 && cb.Items[0].ToString().StartsWith("Screen "))
                        text = "Screen 1 (main screen) – 1920 × 1080";      // not the resolution of the PC that made the picture
                    Field(g, r, bg, Color.FromArgb(251, 251, 251));
                    Txt(g, text, k.Font, new Rectangle(r.X + S(11), r.Y, r.Width - S(40), r.Height), Color.FromArgb(27, 27, 27), false);
                    Glyph(g, "", new Rectangle(r.Right - S(32), r.Y, S(22), r.Height), Color.FromArgb(96, 96, 96), 7f);
                }
                else if (k is TextBox)
                {
                    Field(g, r, bg, Color.FromArgb(249, 249, 249));
                    Txt(g, k.Text, k.Font, new Rectangle(r.X + S(10), r.Y, r.Width - S(14), r.Height), Color.FromArgb(27, 27, 27), false);
                }
                else if (btn != null)
                {
                    bool accent = btn.DialogResult == DialogResult.OK;
                    using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
                    var inner = new Rectangle(r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
                    Theme.FillRound(g, inner, accent ? Color.FromArgb(0, 95, 184) : Color.FromArgb(251, 251, 251), S(4));
                    using (var path = Theme.RoundRect(inner, S(4)))
                    using (var p = new Pen(accent ? Color.FromArgb(0, 84, 166) : Color.FromArgb(222, 222, 222)))
                        g.DrawPath(p, path);
                    Txt(g, k.Text, k.Font, inner, accent ? Color.White : Color.FromArgb(27, 27, 27), true);
                }
                else if (chk != null)
                {
                    Size gs;
                    using (var mg = Graphics.FromImage(new Bitmap(1, 1)))
                        gs = CheckBoxRenderer.GetGlyphSize(mg, System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedNormal);
                    var box = new Rectangle(r.X, r.Y + (r.Height - gs.Height) / 2, gs.Width, gs.Height);
                    using (var b = new SolidBrush(bg)) g.FillRectangle(b, Rectangle.Inflate(box, 1, 1));
                    var inner = new Rectangle(box.X, box.Y, box.Width - 1, box.Height - 1);
                    if (chk.Checked)
                    {
                        Theme.FillRound(g, inner, Color.FromArgb(0, 95, 184), S(3));
                        Glyph(g, "", new Rectangle(box.X, box.Y + 1, box.Width, box.Height), Color.White, 7f);
                    }
                    else
                    {
                        Theme.FillRound(g, inner, Color.FromArgb(246, 246, 246), S(3));
                        using (var path = Theme.RoundRect(inner, S(3)))
                        using (var p = new Pen(Color.FromArgb(138, 138, 138))) g.DrawPath(p, path);
                    }
                }
                Win11Controls(g, k, new Point(r.X, r.Y), bg);
            }
        }

        /// <summary>Text drawn by GDI+, antialiased: GDI text on a bitmap that a hidden form printed comes out jagged.</summary>
        static void Txt(Graphics g, string text, Font f, Rectangle r, Color c, bool center)
        {
            using (var sf = new StringFormat(StringFormatFlags.NoWrap) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter,
                                                                         Alignment = center ? StringAlignment.Center : StringAlignment.Near })
            using (var b = new SolidBrush(c))
                g.DrawString(text, f, b, r, sf);
        }

        /// <summary>A Windows 11 input field: rounded, a hairline border and a darker line at the bottom.</summary>
        static void Field(Graphics g, Rectangle r, Color bg, Color fill)
        {
            using (var b = new SolidBrush(bg)) g.FillRectangle(b, r);
            var inner = new Rectangle(r.X + 1, r.Y + 1, r.Width - 3, r.Height - 3);
            using (var path = Theme.RoundRect(inner, S(4)))
            {
                var old = g.Clip;
                g.SetClip(path, CombineMode.Intersect);
                using (var b = new SolidBrush(fill)) g.FillRectangle(b, inner);
                using (var p = new Pen(Color.FromArgb(134, 134, 134), 1f)) g.DrawLine(p, inner.Left, inner.Bottom - 1, inner.Right, inner.Bottom - 1);
                g.Clip = old;
                using (var p = new Pen(Color.FromArgb(222, 222, 222))) g.DrawPath(p, path);
            }
        }

        // ================================================================= desktop

        class Desk : IDisposable
        {
            public Bitmap Wall, Canvas; public Graphics G; public int W, H; public bool Dark;
            public Rectangle Work;
            public void Dispose() { G.Dispose(); Wall.Dispose(); Canvas.Dispose(); }
        }

        static Desk NewDesk(bool dark, int variant, bool tray, Bitmap wall = null)
        {
            int w = S(DeskW), h = S(DeskH);
            var d = new Desk { W = w, H = h, Dark = dark };
            d.Wall = wall ?? Wallpaper(w, h, dark, variant);
            d.Canvas = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            d.G = Graphics.FromImage(d.Canvas);
            d.G.SmoothingMode = SmoothingMode.AntiAlias;
            d.G.InterpolationMode = InterpolationMode.HighQualityBicubic;
            d.G.PixelOffsetMode = PixelOffsetMode.HighQuality;
            d.G.DrawImage(d.Wall, new Rectangle(0, 0, w, h));
            var tb = new Rectangle(0, h - S(48), w, S(48));
            DrawTaskbar(d, tb, tray);
            d.Work = new Rectangle(0, 0, w, tb.Top);
            return d;
        }

        static Bitmap Wallpaper(int w, int h, bool dark, int variant)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var all = new Rectangle(0, 0, w, h);
                Color top = dark ? Color.FromArgb(14, 20, 44) : Color.FromArgb(226, 234, 252);
                Color bottom = dark ? Color.FromArgb(30, 16, 52) : Color.FromArgb(240, 230, 250);
                using (var br = new LinearGradientBrush(all, top, bottom, 70f)) g.FillRectangle(br, all);
                // soft light blobs, a calm abstract "bloom" (own design)
                float[][] blobs = dark
                    ? new[]
                    {
                        new float[] { 0.70f, 0.38f, 0.55f, 0x3B6BFF, 150 }, new float[] { 0.30f, 0.72f, 0.45f, 0x18B4E8, 105 },
                        new float[] { 0.88f, 0.86f, 0.38f, 0xB05CF7, 120 }, new float[] { 0.45f, 0.18f, 0.30f, 0x2BD9F0, 70 },
                        new float[] { 0.10f, 0.20f, 0.35f, 0x6D4AFF, 80 },
                    }
                    : new[]
                    {
                        new float[] { 0.70f, 0.38f, 0.55f, 0x7FA8FF, 170 }, new float[] { 0.28f, 0.72f, 0.45f, 0x7FE0F5, 150 },
                        new float[] { 0.88f, 0.86f, 0.38f, 0xD6B0FF, 170 }, new float[] { 0.45f, 0.18f, 0.30f, 0xA8F0FF, 120 },
                        new float[] { 0.10f, 0.22f, 0.35f, 0xC2B5FF, 120 },
                    };
                int shift = variant * 97;
                foreach (var b in blobs)
                {
                    float cx = ((b[0] * w + shift * (variant % 2 == 0 ? 1 : -1)) % w + w) % w, cy = b[1] * h, r = b[2] * Math.Max(w, h) * 0.55f;
                    if (w > 3 * h) { cx = b[0] * w; r = b[2] * h * 1.6f; }
                    var c = Color.FromArgb((int)b[4], Color.FromArgb((int)b[3] | unchecked((int)0xFF000000)));
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(cx - r, cy - r * 0.75f, 2 * r, 1.5f * r);
                        using (var pb = new PathGradientBrush(path) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c) } })
                            g.FillPath(pb, path);
                    }
                }
                if (w > 3 * h)   // the spanning wallpaper of the three monitors gets more blobs along its width
                    for (int i = 0; i < 6; i++)
                    {
                        float cx = (i + 0.5f) * w / 6f, cy = h * (i % 2 == 0 ? 0.35f : 0.7f), r = h * 0.7f;
                        var c = Color.FromArgb(90, i % 3 == 0 ? Color.FromArgb(59, 107, 255) : i % 3 == 1 ? Color.FromArgb(176, 92, 247) : Color.FromArgb(24, 180, 232));
                        using (var path = new GraphicsPath())
                        {
                            path.AddEllipse(cx - r, cy - r * 0.6f, 2 * r, 1.2f * r);
                            using (var pb = new PathGradientBrush(path) { CenterColor = c, SurroundColors = new[] { Color.FromArgb(0, c) } })
                                g.FillPath(pb, path);
                        }
                    }
            }
            return bmp;
        }

        /// <summary>A Windows 11 style taskbar: centered start, search, task view and a few demo apps.</summary>
        static void DrawTaskbar(Desk d, Rectangle tb, bool tray)
        {
            var g = d.G;
            Acrylic(d, tb, d.Dark ? Color.FromArgb(218, 32, 32, 32) : Color.FromArgb(218, 238, 238, 240));
            using (var p = new Pen(d.Dark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(24, 0, 0, 0)))
                g.DrawLine(p, tb.Left, tb.Top, tb.Right, tb.Top);
            Color fg = d.Dark ? Color.FromArgb(240, 240, 240) : Color.FromArgb(30, 30, 30);
            string[] pinned = { "Files", "Browser", "Mail", "Music" };
            int btn = S(40), gap = S(4), icon = S(24);
            int n = 3 + pinned.Length;
            int x = tb.Left + (tb.Width - (n * btn + (n - 1) * gap)) / 2, y = tb.Top + (tb.Height - btn) / 2;
            for (int i = 0; i < n; i++, x += btn + gap)
            {
                var b = new Rectangle(x, y, btn, btn);
                var ir = new Rectangle(b.X + (btn - icon) / 2, b.Y + (btn - icon) / 2, icon, icon);
                if (i == 0) DrawStart(g, ir);
                else if (i < 3) Glyph(g, i == 1 ? "\uE721" : "\uE7C4", ir, fg, 11f);
                else
                {
                    var a = Find(pinned[i - 3]);
                    bool active = i == 4;
                    if (active) Theme.FillRound(g, b, d.Dark ? Color.FromArgb(22, 255, 255, 255) : Color.FromArgb(150, 255, 255, 255), S(4));
                    using (var bmp = MakeIcon(a, icon)) g.DrawImage(bmp, ir);
                    if (i == 3 || active)
                    {
                        int lw = active ? S(16) : S(6);
                        Theme.FillRound(g, new Rectangle(b.X + (btn - lw) / 2, b.Bottom - S(3), lw, S(3)),
                            active ? (d.Dark ? Color.FromArgb(96, 205, 255) : Color.FromArgb(0, 95, 184)) : Color.FromArgb(150, fg), S(1));
                    }
                }
            }
            if (!tray) return;
            int rx = tb.Right - S(12);
            var clock = new Rectangle(rx - S(78), tb.Top, S(78), tb.Height);
            using (var f = new Font("Segoe UI", 9f))
            {
                TextRenderer.DrawText(g, "10:24 AM", f, new Rectangle(clock.X, clock.Y + S(7), clock.Width, S(18)), fg, TextFormatFlags.Right | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(g, "12/7/2026", f, new Rectangle(clock.X, clock.Y + S(24), clock.Width, S(18)), fg, TextFormatFlags.Right | TextFormatFlags.SingleLine);
            }
            int gx = clock.Left - S(14);
            foreach (var gl in new[] { "\uE83F", "\uE767", "\uE701" })
            {
                gx -= S(20);
                Glyph(g, gl, new Rectangle(gx, tb.Top, S(20), tb.Height), fg, 10f);
            }
            Glyph(g, "\uE70E", new Rectangle(gx - S(30), tb.Top, S(20), tb.Height), fg, 8f);
        }

        static void DrawStart(Graphics g, Rectangle r)
        {
            int gap = Math.Max(1, r.Width / 12), q = (r.Width - gap) / 2;
            using (var br = new LinearGradientBrush(r, Color.FromArgb(82, 196, 255), Color.FromArgb(0, 103, 192), 45f))
                for (int i = 0; i < 4; i++)
                {
                    var c = new Rectangle(r.X + (i % 2) * (q + gap), r.Y + (i / 2) * (q + gap), q, q);
                    using (var p = Theme.RoundRect(c, Math.Max(1, q / 8))) g.FillPath(br, p);
                }
        }

        static void Glyph(Graphics g, string glyph, Rectangle r, Color c, float pt)
        {
            using (var f = new Font("Segoe MDL2 Assets", pt))
                TextRenderer.DrawText(g, glyph, f, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        // ================================================================= ToolRow parts

        /// <summary>Places the bar like the app does (AppBar beside the taskbar, or floating) and draws it.</summary>
        static ItemPanel DrawDock(Desk d, string edge, int hover, int insert, out Rectangle r)
        {
            var p = new ItemPanel(app) { Source = () => app.Store.Items };
            bool vertical = edge == "left" || edge == "right";
            p.Vertical = vertical;
            p.GripSize = edge == "float" ? S(12) : 0;
            p.Align = curAlign;
            Rectangle wa = d.Work;
            if (edge == "float")
            {
                Size fs = p.MeasureBar((int)(wa.Width * 0.9));
                r = new Rectangle(wa.Left + (wa.Width - fs.Width) / 2, wa.Bottom - fs.Height - S(16), fs.Width, fs.Height);
            }
            else
            {
                Size sz = p.MeasureBar(vertical ? wa.Height : wa.Width);
                int thick = vertical ? sz.Width : sz.Height;
                switch (edge)
                {
                    case "top": r = new Rectangle(wa.Left, wa.Top, wa.Width, thick); break;
                    case "left": r = new Rectangle(wa.Left, wa.Top, thick, wa.Height); break;
                    case "right": r = new Rectangle(wa.Right - thick, wa.Top, thick, wa.Height); break;
                    default: r = new Rectangle(wa.Left, wa.Bottom - thick, wa.Width, thick); break;
                }
            }
            p.Size = r.Size;
            using (var frame = p.RenderFrame(hover, insert))
            {
                if (edge == "float")
                {
                    Shadow(d.G, r, S(8));
                    using (var path = Theme.RoundRect(r, S(8)))
                    {
                        var old = d.G.Clip;
                        d.G.SetClip(path);
                        Acrylic(d, r, GlassColor());
                        d.G.DrawImage(frame, r);
                        d.G.Clip = old;
                    }
                }
                else
                {
                    Acrylic(d, r, GlassColor());
                    d.G.DrawImage(frame, r);
                }
            }
            return p;
        }

        static Color GlassColor()
        {
            uint t = app.Theme.GlassTint;   // ABGR, as given to SetWindowCompositionAttribute
            return Color.FromArgb((int)(t >> 24), (int)(t & 0xFF), (int)((t >> 8) & 0xFF), (int)((t >> 16) & 0xFF));
        }

        static void DrawHint(Desk d, string text, Rectangle anchor, string side)
        {
            Size s = HintForm.Measure(app, text);
            int gap = S(8), x, y;
            switch (side)
            {
                case "below": x = anchor.Left + (anchor.Width - s.Width) / 2; y = anchor.Bottom + gap; break;
                case "right": x = anchor.Right + gap; y = anchor.Top + (anchor.Height - s.Height) / 2; break;
                default: x = anchor.Left + (anchor.Width - s.Width) / 2; y = anchor.Top - gap - s.Height; break;
            }
            x = Math.Max(S(4), Math.Min(x, d.W - s.Width - S(4)));   // the real hint stays on the screen too
            using (var bmp = new Bitmap(s.Width, s.Height, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp)) HintForm.PaintHint(g, app, text, new Rectangle(0, 0, s.Width, s.Height));
                DrawWindow(d.G, bmp, new Rectangle(x, y, s.Width, s.Height), S(4), true);
            }
        }

        static void DrawCursor(Graphics g, int x, int y)
        {
            float k = app.ScaleF;
            var pts = new[] { new PointF(0, 0), new PointF(0, 17), new PointF(4.2f, 13), new PointF(7, 19.5f), new PointF(9.4f, 18.5f), new PointF(6.6f, 12.2f), new PointF(12, 12.2f) };
            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(x + pts[i].X * k, y + pts[i].Y * k);
            using (var b = new SolidBrush(Color.White)) g.FillPolygon(b, pts);
            using (var p = new Pen(Color.Black, Math.Max(1f, k))) { p.LineJoin = LineJoin.Round; g.DrawPolygon(p, pts); }
        }

        // ================================================================= drawing helpers

        /// <summary>Windows 11 style icons for things that are not programs: drive, folder, document, website.</summary>
        static Bitmap MakeKindIcon(string kind, int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float u = px / 32f;   // drawn on a 32 x 32 grid
                if (kind == "folder") DrawFolder(g, u);
                else if (kind == "drive") DrawDrive(g, u);
                else
                {
                    DrawPage(g, u);
                    if (kind == "sheet") DrawSheet(g, u); else DrawGlobe(g, u);
                }
            }
            return bmp;
        }

        static RectangleF Rg(float x, float y, float w, float h, float u) { return new RectangleF(x * u, y * u, w * u, h * u); }
        static PointF Pt(float x, float y, float u) { return new PointF(x * u, y * u); }

        static void DrawFolder(Graphics g, float u)
        {
            var back = Color.FromArgb(222, 150, 18);
            using (var b = new SolidBrush(back))
            {
                using (var tab = Round(Rg(2, 5, 12, 6, u), 1.6f * u)) g.FillPath(b, tab);
                using (var body = Round(Rg(2, 7.5f, 28, 18.5f, u), 2f * u)) g.FillPath(b, body);
            }
            var fr = Rg(2, 11, 28, 16, u);
            using (var front = Round(fr, 2f * u))
            using (var br = new LinearGradientBrush(new RectangleF(fr.X, fr.Y - 1, fr.Width, fr.Height + 2), Color.FromArgb(255, 220, 110), Color.FromArgb(248, 185, 40), 90f))
                g.FillPath(br, front);
            using (var p = new Pen(Color.FromArgb(120, 255, 244, 200), Math.Max(1f, 0.8f * u)))
                g.DrawLine(p, Pt(4, 11.6f, u), Pt(28, 11.6f, u));
        }

        static void DrawDrive(Graphics g, float u)
        {
            var r = Rg(2.5f, 9, 27, 14.5f, u);
            using (var body = Round(r, 2.6f * u))
            {
                using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(246, 247, 249), Color.FromArgb(200, 204, 210), 90f))
                    g.FillPath(br, body);
                var old = g.Clip;
                g.SetClip(body);
                using (var b = new SolidBrush(Color.FromArgb(104, 111, 122))) g.FillRectangle(b, Rg(2.5f, 18, 27, 6, u));
                g.Clip = old;
                using (var p = new Pen(Color.FromArgb(110, 116, 126), Math.Max(1f, 0.7f * u))) g.DrawPath(p, body);
            }
            using (var b = new SolidBrush(Color.FromArgb(80, 200, 255))) g.FillEllipse(b, Rg(23.2f, 19.4f, 2.8f, 2.8f, u));
        }

        static void DrawPage(Graphics g, float u)
        {
            var page = new[] { Pt(6.5f, 2, u), Pt(19.5f, 2, u), Pt(26, 8.5f, u), Pt(26, 30, u), Pt(6.5f, 30, u) };
            using (var b = new SolidBrush(Color.FromArgb(252, 252, 252))) g.FillPolygon(b, page);
            using (var p = new Pen(Color.FromArgb(160, 164, 170), Math.Max(1f, 0.7f * u))) { p.LineJoin = LineJoin.Round; g.DrawPolygon(p, page); }
            var fold = new[] { Pt(19.5f, 2, u), Pt(19.5f, 8.5f, u), Pt(26, 8.5f, u) };
            using (var b = new SolidBrush(Color.FromArgb(214, 217, 222))) g.FillPolygon(b, fold);
            using (var p = new Pen(Color.FromArgb(160, 164, 170), Math.Max(1f, 0.7f * u))) { p.LineJoin = LineJoin.Round; g.DrawPolygon(p, fold); }
        }

        static void DrawSheet(Graphics g, float u)
        {
            var r = Rg(9.5f, 13, 13.5f, 13, u);
            using (var b = new SolidBrush(Color.FromArgb(24, 138, 78))) g.FillRectangle(b, r);
            using (var p = new Pen(Color.White, Math.Max(1f, 0.9f * u)))
            {
                g.DrawLine(p, Pt(9.5f, 17.3f, u), Pt(23, 17.3f, u));
                g.DrawLine(p, Pt(9.5f, 21.6f, u), Pt(23, 21.6f, u));
                g.DrawLine(p, Pt(14.2f, 13, u), Pt(14.2f, 26, u));
            }
        }

        static void DrawGlobe(Graphics g, float u)
        {
            var r = Rg(9.5f, 12.5f, 13.5f, 13.5f, u);
            using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(90, 180, 255), Color.FromArgb(12, 96, 210), 90f))
                g.FillEllipse(br, r);
            using (var p = new Pen(Color.FromArgb(235, 255, 255, 255), Math.Max(1f, 0.8f * u)))
            {
                g.DrawEllipse(p, Rg(13.4f, 12.9f, 5.7f, 12.7f, u));
                g.DrawLine(p, Pt(9.9f, 19.25f, u), Pt(22.6f, 19.25f, u));
            }
        }

        static Bitmap MakeIcon(DemoApp a, int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                var r = new RectangleF(px * 0.04f, px * 0.04f, px * 0.92f, px * 0.92f);
                using (var path = Round(r, px * 0.24f))
                {
                    using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), a.C1, a.C2, 90f)) g.FillPath(br, path);
                    using (var hl = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height * 0.6f + 2), Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                    {
                        var old = g.Clip;
                        g.SetClip(new RectangleF(r.X, r.Y, r.Width, r.Height * 0.6f));
                        g.FillPath(hl, path);
                        g.Clip = old;
                    }
                }
                using (var f = new Font("Segoe MDL2 Assets", px * 0.44f, GraphicsUnit.Pixel))
                using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                using (var wb = new SolidBrush(Color.White))
                    g.DrawString(a.Glyph, f, wb, new RectangleF(0, px * 0.03f, px, px), sf);
            }
            return bmp;
        }

        /// <summary>The ToolRow logo (the same design as make-icon.ps1, small).</summary>
        static Bitmap MakeLogo(int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new RectangleF(0, 0, px, px);
                using (var path = Round(r, px * 0.22f))
                using (var br = new LinearGradientBrush(r, Color.FromArgb(64, 156, 255), Color.FromArgb(124, 77, 255), 45f)) g.FillPath(br, path);
                float q = px * 0.2f, gp = px * 0.1f, o = (px - 2 * q - gp) / 2;
                using (var wb = new SolidBrush(Color.White))
                    for (int i = 0; i < 4; i++) g.FillRectangle(wb, o + (i % 2) * (q + gp), o + (i / 2) * (q + gp), q, q);
            }
            return bmp;
        }

        static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = rad * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Draws window content with Windows 11 rounded corners, a thin border and a soft shadow.</summary>
        static void DrawWindow(Graphics g, Bitmap content, Rectangle r, int radius, bool dark, Color? border = null)
        {
            Shadow(g, r, radius);
            using (var copy = new Bitmap(content))
            {
                copy.SetResolution(96, 96);
                using (var tb = new TextureBrush(copy, WrapMode.Clamp))
                using (var path = Theme.RoundRect(r, radius))
                {
                    tb.TranslateTransform(r.X, r.Y);
                    g.FillPath(tb, path);
                    using (var p = new Pen(border ?? (dark ? Color.FromArgb(70, 70, 70) : Color.FromArgb(205, 205, 205)))) g.DrawPath(p, path);
                }
            }
        }

        static void Shadow(Graphics g, Rectangle r, int radius)
        {
            int blur = S(12), pad = blur * 2;
            using (var sb = new Bitmap(r.Width + 2 * pad, r.Height + 2 * pad, PixelFormat.Format32bppArgb))
            {
                using (var sg = Graphics.FromImage(sb))
                using (var path = Theme.RoundRect(new Rectangle(pad, pad, r.Width, r.Height), radius))
                using (var br = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                {
                    sg.SmoothingMode = SmoothingMode.AntiAlias;
                    sg.FillPath(br, path);
                }
                for (int i = 0; i < 3; i++) BoxBlur(sb, blur / 2);
                g.DrawImage(sb, new Rectangle(r.X - pad, r.Y - pad + S(5), sb.Width, sb.Height));
            }
        }

        /// <summary>Acrylic like DWM draws it: the blurred background with a tint over it.</summary>
        static void Acrylic(Desk d, Rectangle r, Color tint)
        {
            int rad = S(18);
            var big = Rectangle.Intersect(Rectangle.Inflate(r, rad * 2, rad * 2), new Rectangle(0, 0, d.Wall.Width, d.Wall.Height));
            using (var part = d.Wall.Clone(big, PixelFormat.Format32bppArgb))
            {
                for (int i = 0; i < 3; i++) BoxBlur(part, rad);
                d.G.DrawImage(part, r, new Rectangle(r.X - big.X, r.Y - big.Y, r.Width, r.Height), GraphicsUnit.Pixel);
            }
            using (var b = new SolidBrush(tint)) d.G.FillRectangle(b, r);
        }

        static void BoxBlur(Bitmap bmp, int rad)
        {
            if (rad < 1) return;
            var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
            var data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            int w = bmp.Width, h = bmp.Height;
            var px = new int[w * h];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            var tmp = new int[w * h];
            Blur1D(px, tmp, w, h, rad, true);
            Blur1D(tmp, px, w, h, rad, false);
            Marshal.Copy(px, 0, data.Scan0, px.Length);
            bmp.UnlockBits(data);
        }

        static void Blur1D(int[] src, int[] dst, int w, int h, int rad, bool horizontal)
        {
            int lines = horizontal ? h : w, len = horizontal ? w : h, win = 2 * rad + 1;
            for (int l = 0; l < lines; l++)
            {
                int sa = 0, sr = 0, sg = 0, sb = 0;
                for (int i = -rad; i <= rad; i++)
                {
                    int c = src[Idx(l, Math.Max(0, Math.Min(len - 1, i)), w, horizontal)];
                    sa += (c >> 24) & 255; sr += (c >> 16) & 255; sg += (c >> 8) & 255; sb += c & 255;
                }
                for (int i = 0; i < len; i++)
                {
                    dst[Idx(l, i, w, horizontal)] = ((sa / win) << 24) | ((sr / win) << 16) | ((sg / win) << 8) | (sb / win);
                    int cOut = src[Idx(l, Math.Max(0, i - rad), w, horizontal)];
                    int cIn = src[Idx(l, Math.Min(len - 1, i + rad + 1), w, horizontal)];
                    sa += ((cIn >> 24) & 255) - ((cOut >> 24) & 255);
                    sr += ((cIn >> 16) & 255) - ((cOut >> 16) & 255);
                    sg += ((cIn >> 8) & 255) - ((cOut >> 8) & 255);
                    sb += (cIn & 255) - (cOut & 255);
                }
            }
        }

        static int Idx(int line, int i, int w, bool horizontal) { return horizontal ? line * w + i : i * w + line; }

        static Rectangle Offset(Rectangle r, Point p) { r.Offset(p); return r; }

        /// <summary>Forms that are never shown still need their window handles to draw themselves.</summary>
        static void CreateHandles(Control c)
        {
            var m = typeof(Control).GetMethod("CreateControl", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(bool) }, null);
            m.Invoke(c, new object[] { true });
        }

        static Bitmap Scaled(Bitmap src, float k)
        {
            var b = new Bitmap((int)(src.Width * k), (int)(src.Height * k), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, new Rectangle(0, 0, b.Width, b.Height));
            }
            return b;
        }

        static void Crop(Bitmap src, Rectangle r, string file)
        {
            r.Intersect(new Rectangle(0, 0, src.Width, src.Height));
            using (var c = src.Clone(r, PixelFormat.Format32bppArgb)) Save(c, file);
        }

        static void Save(Bitmap b, string file)
        {
            b.Save(Path.Combine(outDir, file), ImageFormat.Png);
            Console.WriteLine("  " + file + "  " + b.Width + "x" + b.Height);
        }
    }
}
