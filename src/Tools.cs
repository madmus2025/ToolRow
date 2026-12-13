using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ToolRow
{
    /// <summary>A tool built into ToolRow: the volume mixer, the microphone switch, the screen brightness …</summary>
    public class ToolInfo
    {
        public readonly string Id, De, En;
        /// <summary>Opens a popup next to its icon (mixer, brightness); the others do their job on a click.</summary>
        public readonly bool Popup;
        /// <summary>More words the search finds it by, in both languages.</summary>
        public readonly string[] Words;

        public ToolInfo(string id, string de, string en, bool popup, params string[] words)
        {
            Id = id; De = de; En = en; Popup = popup; Words = words;
        }

        public string Path { get { return Tools.Prefix + Id; } }
        public string Name { get { return L.T(De, En); } }
        public DockItem NewItem() { return new DockItem { Name = Name, Path = Path }; }
    }

    /// <summary>
    /// Tools built into ToolRow that sit on the bar like any icon. They are stored as ordinary links with a
    /// "toolrow:" address, so an older ToolRow (or one on another PC sharing the data folder) keeps the entry.
    /// </summary>
    public static class Tools
    {
        public const string Prefix = "toolrow:";

        public static readonly ToolInfo Mixer = new ToolInfo("mixer", "Lautstärkemixer", "Volume mixer", true,
            "Lautstärke", "Volume", "Mixer", "Sound", "Audio", "Ton");
        public static readonly ToolInfo Mic = new ToolInfo("mic", "Mikrofon", "Microphone", false,
            "Mikro", "Mic", "Stumm", "Mute", "Aufnahme", "Recording");
        public static readonly ToolInfo Brightness = new ToolInfo("brightness", "Bildschirmhelligkeit", "Screen brightness", true,
            "Helligkeit", "Brightness", "Monitor", "Bildschirm", "Display");
        public static readonly ToolInfo Input = new ToolInfo("input", "Monitoreingang", "Monitor input", true,
            "Eingang", "Eingangsquelle", "Quelle", "Input", "Source", "HDMI", "DisplayPort", "USB-C", "Umschalten", "Switch", "KVM", "DDC");
        public static readonly ToolInfo Night =new ToolInfo("nightlight", "Nachtmodus", "Night light", false,
            "Nachtlicht", "Blaulicht", "Blue light", "Night");
        public static readonly ToolInfo Desktop = new ToolInfo("desktop", "Desktop anzeigen", "Show desktop", false,
            "Desktop", "Fenster minimieren", "Minimize windows");
        public static readonly ToolInfo Bin = new ToolInfo("recyclebin", "Papierkorb", "Recycle Bin", false,
            "Recycle", "Trash", "Mülleimer", "Löschen", "Delete");

        /// <summary>In the order of the "Add" menu.</summary>
        public static readonly ToolInfo[] All = { Mixer, Mic, Brightness, Input, Night, Desktop, Bin };

        public static bool IsTool(string path) { return path != null && path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase); }
        public static bool IsTool(DockItem it) { return it != null && it.IsLink && IsTool(it.Path); }

        /// <summary>The tool behind an address; null for anything else (and for a tool of a newer ToolRow).</summary>
        public static ToolInfo Find(string path)
        {
            if (!IsTool(path)) return null;
            foreach (var t in All) if (string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }

        public static ToolInfo Of(DockItem it) { return it != null && it.IsLink ? Find(it.Path) : null; }
        public static bool IsMixer(DockItem it) { return Of(it) == Mixer; }
        /// <summary>True for the tools whose click opens a popup.</summary>
        public static bool HasPopup(DockItem it) { var t = Of(it); return t != null && t.Popup; }

        public static string MixerName { get { return Mixer.Name; } }
        public static DockItem NewMixer() { return Mixer.NewItem(); }

        // ------------------------------------------------------------------ what the icons show, set by App

        /// <summary>Mixer: -1 no output device, 0..3 sound waves; plus mute.</summary>
        public static int IconLevel = 3;
        public static bool IconMute;
        /// <summary>Microphone: -1 none, 0 on, 1 muted.</summary>
        public static int MicState;
        /// <summary>Night light: -1 not available, 0 off, 1 on.</summary>
        public static int NightState = -1;
        public static bool BinFull;

        public static int LevelOf(float volume) { return volume <= 0.001f ? 0 : volume < 0.34f ? 1 : volume < 0.67f ? 2 : 3; }

        static readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>();

        /// <summary>The icon of a tool at px × px, in its current state.</summary>
        public static Bitmap Icon(string path, int px)
        {
            ToolInfo t = Find(path);
            // the Recycle Bin looks exactly like the one on the desktop (from Windows' own icons, loaded like file icons)
            if (t == Bin) return IconCache.Get(BinFull ? "stock:32" : "stock:31", px);
            string state = t == Mixer ? IconLevel + "|" + IconMute : t == Mic ? MicState.ToString() : t == Night ? NightState.ToString() : "";
            string key = (t == null ? "?" : t.Id) + "|" + px + "|" + state;
            lock (icons)
            {
                Bitmap b;
                if (!icons.TryGetValue(key, out b))
                {
                    b = t == Mixer ? MixerIcon(px, IconLevel, IconMute) : t == Mic ? MicIcon(px, MicState)
                        : t == Brightness ? SunIcon(px) : t == Input ? InputIcon(px) : t == Night ? MoonIcon(px, NightState) : t == Desktop ? DesktopIcon(px) : UnknownIcon(px);
                    icons[key] = b;
                }
                return b;
            }
        }

        // all tool icons are drawn on a 32 × 32 grid in one style: slate grey bodies, blue for "on", red for "off"
        static readonly Color SlateLight = Color.FromArgb(164, 176, 192), SlateDark = Color.FromArgb(92, 104, 122);
        static readonly Color Blue = Color.FromArgb(40, 140, 235), Red = Color.FromArgb(232, 72, 77), Faint = Color.FromArgb(150, 150, 160);

        static Graphics Canvas(Bitmap bmp, int px)
        {
            var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.ScaleTransform(px / 32f, px / 32f);
            return g;
        }

        static LinearGradientBrush Slate(float top, float bottom)
        {
            return new LinearGradientBrush(new RectangleF(0, top, 32, bottom - top), SlateLight, SlateDark, 90f);
        }

        /// <summary>A loudspeaker: slate body, blue waves for the volume, a red cross when muted.</summary>
        public static Bitmap MixerIcon(int px, int level, bool mute)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Canvas(bmp, px))
            {
                using (var p = new GraphicsPath())
                {
                    p.AddPolygon(new[] {
                        new PointF(3.2f, 11.6f), new PointF(9.8f, 11.6f), new PointF(16.6f, 5.2f), new PointF(18.6f, 5.6f),
                        new PointF(18.6f, 26.4f), new PointF(16.6f, 26.8f), new PointF(9.8f, 20.4f), new PointF(3.2f, 20.4f) });
                    using (var br = Slate(4, 28))
                    {
                        g.FillPath(br, p);
                        using (var pen = new Pen(br, 1.6f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
                    }
                    using (var pen = new Pen(Color.FromArgb(70, 30, 38, 50), 0.8f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
                }
                // light edge between body and cone
                using (var pen = new Pen(Color.FromArgb(90, 255, 255, 255), 0.9f)) g.DrawLine(pen, 10.3f, 12.6f, 10.3f, 19.4f);

                if (mute || level < 0)
                {
                    using (var pen = new Pen(level < 0 ? Faint : Red, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawLine(pen, 22.2f, 12.2f, 29.4f, 19.8f);
                        g.DrawLine(pen, 29.4f, 12.2f, 22.2f, 19.8f);
                    }
                }
                else
                {
                    float[] radius = { 5.4f, 9.2f, 13f };
                    for (int i = 0; i < 3; i++)
                    {
                        float r = radius[i], sweep = 96f - i * 8f;
                        Color c = i < level ? Blue : Color.FromArgb(70, 128, 138, 152);
                        using (var pen = new Pen(c, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            g.DrawArc(pen, 16.6f - r, 16f - r, 2 * r, 2 * r, -sweep / 2, sweep);
                    }
                }
            }
            return bmp;
        }

        /// <summary>A microphone: slate capsule on a blue stand while it is on; a red slash through it when muted.</summary>
        public static Bitmap MicIcon(int px, int state)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Canvas(bmp, px))
            {
                Color stand = state == 0 ? Blue : state > 0 ? Color.FromArgb(128, 138, 152) : Faint;
                using (var cap = Theme.RoundRect(new RectangleF(10.6f, 2.6f, 10.8f, 17.4f), 5.4f))
                {
                    using (var br = Slate(2, 20)) g.FillPath(br, cap);
                    using (var pen = new Pen(Color.FromArgb(70, 30, 38, 50), 0.8f)) g.DrawPath(pen, cap);
                }
                using (var pen = new Pen(Color.FromArgb(80, 255, 255, 255), 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    for (int i = 0; i < 3; i++) g.DrawLine(pen, 13.4f, 7.4f + i * 3.2f, 18.6f, 7.4f + i * 3.2f);
                using (var pen = new Pen(stand, 2.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawArc(pen, 6.6f, 6.4f, 18.8f, 17.6f, 0, 180);
                    g.DrawLine(pen, 16f, 24.2f, 16f, 28f);
                    g.DrawLine(pen, 11.4f, 28.4f, 20.6f, 28.4f);
                }
                if (state != 0) Slash(g, state < 0 ? Faint : Red);
            }
            return bmp;
        }

        /// <summary>A diagonal line across the icon with a transparent gap around it, so it stands out on any background.</summary>
        static void Slash(Graphics g, Color c)
        {
            var old = g.CompositingMode;
            g.CompositingMode = CompositingMode.SourceCopy;
            using (var gap = new Pen(Color.Transparent, 5.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(gap, 5.4f, 4.2f, 27.2f, 27.4f);
            g.CompositingMode = old;
            using (var pen = new Pen(c, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, 5.4f, 4.2f, 27.2f, 27.4f);
        }

        /// <summary>A sun for the screen brightness.</summary>
        public static Bitmap SunIcon(int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Canvas(bmp, px))
            {
                using (var pen = new Pen(Color.FromArgb(246, 168, 36), 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    for (int i = 0; i < 8; i++)
                    {
                        double a = i * Math.PI / 4;
                        float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                        g.DrawLine(pen, 16 + 10.2f * c, 16 + 10.2f * s, 16 + 13.6f * c, 16 + 13.6f * s);
                    }
                var core = new RectangleF(9.4f, 9.4f, 13.2f, 13.2f);
                using (var br = new LinearGradientBrush(core, Color.FromArgb(255, 214, 90), Color.FromArgb(242, 146, 22), 90f)) g.FillEllipse(br, core);
                using (var pen = new Pen(Color.FromArgb(70, 120, 60, 0), 0.8f)) g.DrawEllipse(pen, core);
                using (var pen = new Pen(Color.FromArgb(110, 255, 255, 255), 1.1f)) g.DrawArc(pen, 11.6f, 11.6f, 8.8f, 8.8f, 200, 70);
            }
            return bmp;
        }

        /// <summary>A crescent moon for the night light: warm amber when it is on, slate when it is off.</summary>
        public static Bitmap MoonIcon(int px, int state)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Canvas(bmp, px))
            using (var p = Crescent(15f, 17f, 11.4f, 21.6f, 10.6f, 9.6f))
            {
                Color top = state > 0 ? Color.FromArgb(255, 206, 84) : state == 0 ? SlateLight : Color.FromArgb(200, 200, 206);
                Color bottom = state > 0 ? Color.FromArgb(240, 136, 24) : state == 0 ? SlateDark : Color.FromArgb(160, 160, 168);
                using (var br = new LinearGradientBrush(new RectangleF(0, 4, 32, 26), top, bottom, 90f)) g.FillPath(br, p);
                using (var pen = new Pen(Color.FromArgb(70, 30, 38, 50), 0.8f)) g.DrawPath(pen, p);
                if (state > 0)
                    using (var br = new SolidBrush(Color.FromArgb(255, 206, 84)))
                    {
                        Star(g, br, 24.6f, 19.6f, 2.2f);
                        Star(g, br, 27.4f, 12.6f, 1.4f);
                    }
            }
            return bmp;
        }

        /// <summary>The part of circle 1 that circle 2 does not cover.</summary>
        static GraphicsPath Crescent(float x1, float y1, float r1, float x2, float y2, float r2)
        {
            double dx = x2 - x1, dy = y2 - y1, d = Math.Sqrt(dx * dx + dy * dy);
            double a = (r1 * r1 - r2 * r2 + d * d) / (2 * d), h = Math.Sqrt(Math.Max(0, r1 * r1 - a * a));
            double mx = x1 + a * dx / d, my = y1 + a * dy / d;
            double px1 = mx - h * dy / d, py1 = my + h * dx / d, px2 = mx + h * dy / d, py2 = my - h * dx / d;
            float s1 = Deg(px1 - x1, py1 - y1), e1 = Deg(px2 - x1, py2 - y1);
            float s2 = Deg(px2 - x2, py2 - y2), e2 = Deg(px1 - x2, py1 - y2);
            float sweep1 = e1 - s1; if (sweep1 < 0) sweep1 += 360;          // the outer edge, away from circle 2
            float sweep2 = e2 - s2; if (sweep2 > 0) sweep2 -= 360;          // back along circle 2, inside circle 1
            var p = new GraphicsPath();
            p.AddArc(x1 - r1, y1 - r1, 2 * r1, 2 * r1, s1, sweep1);
            p.AddArc(x2 - r2, y2 - r2, 2 * r2, 2 * r2, s2, sweep2);
            p.CloseFigure();
            return p;
        }

        static float Deg(double x, double y) { return (float)(Math.Atan2(y, x) * 180 / Math.PI); }

        static void Star(Graphics g, Brush b, float cx, float cy, float r)
        {
            var pts = new PointF[8];
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4 - Math.PI / 2;
                float rr = i % 2 == 0 ? r : r * 0.38f;
                pts[i] = new PointF(cx + rr * (float)Math.Cos(a), cy + rr * (float)Math.Sin(a));
            }
            g.FillPolygon(b, pts);
        }

        /// <summary>A screen showing the blue desktop.</summary>
        public static Bitmap DesktopIcon(int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Canvas(bmp, px))
            {
                using (var br = Slate(4, 30))
                {
                    using (var frame = Theme.RoundRect(new RectangleF(2.6f, 4.6f, 26.8f, 19.2f), 2.4f)) g.FillPath(br, frame);
                    g.FillRectangle(br, 14f, 23f, 4f, 3.6f);
                    using (var pen = new Pen(br, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, 10.4f, 27.6f, 21.6f, 27.6f);
                }
                var screen = new RectangleF(4.4f, 6.4f, 23.2f, 15.6f);
                using (var br = new LinearGradientBrush(screen, Color.FromArgb(78, 168, 248), Color.FromArgb(22, 92, 200), 90f))
                using (var p = Theme.RoundRect(screen, 1f)) g.FillPath(br, p);
                using (var br = new SolidBrush(Color.FromArgb(60, 255, 255, 255)))
                    g.FillPolygon(br, new[] { new PointF(4.4f, 22f), new PointF(18f, 6.4f), new PointF(27.6f, 6.4f), new PointF(27.6f, 8f), new PointF(12f, 22f) });
            }
            return bmp;
        }

        /// <summary>A screen with two arrows across it, one each way: switching the monitor's input.</summary>
        public static Bitmap InputIcon(int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Canvas(bmp, px))
            {
                using (var br = Slate(4, 30))
                {
                    using (var frame = Theme.RoundRect(new RectangleF(2.6f, 4.6f, 26.8f, 19.2f), 2.4f)) g.FillPath(br, frame);
                    g.FillRectangle(br, 14f, 23f, 4f, 3.6f);
                    using (var pen = new Pen(br, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(pen, 10.4f, 27.6f, 21.6f, 27.6f);
                }
                var screen = new RectangleF(4.4f, 6.4f, 23.2f, 15.6f);
                using (var br = new LinearGradientBrush(screen, Color.FromArgb(78, 168, 248), Color.FromArgb(22, 92, 200), 90f))
                using (var p = Theme.RoundRect(screen, 1f)) g.FillPath(br, p);
                using (var pen = new Pen(Color.White, 2.1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                {
                    g.DrawLine(pen, 8.4f, 11f, 22.6f, 11f);
                    g.DrawLines(pen, new[] { new PointF(19.6f, 8.2f), new PointF(22.8f, 11f), new PointF(19.6f, 13.8f) });
                    g.DrawLine(pen, 23.6f, 17.4f, 9.4f, 17.4f);
                    g.DrawLines(pen, new[] { new PointF(12.4f, 14.6f), new PointF(9.2f, 17.4f), new PointF(12.4f, 20.2f) });
                }
            }
            return bmp;
        }

        /// <summary>A tool this version does not know (added by a newer ToolRow on another PC).</summary>
        static Bitmap UnknownIcon(int px)
        {
            var bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (var g = Canvas(bmp, px))
            {
                using (var br = Slate(4, 28))
                using (var p = Theme.RoundRect(new RectangleF(4, 4, 24, 24), 5)) g.FillPath(br, p);
                using (var br = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
                    for (int i = 0; i < 3; i++) g.FillEllipse(br, 9.2f + i * 5.4f, 14.2f, 3.6f, 3.6f);
            }
            return bmp;
        }

        // ------------------------------------------------------------------ Windows' own tools and settings

        static void Open(App app, string what, string name)
        {
            app.StartProcess(new ProcessStartInfo(what) { UseShellExecute = true }, name);
        }

        public static void OpenSoundSettings(App app) { Open(app, "ms-settings:sound", L.T("Soundeinstellungen", "Sound settings")); }
        public static void OpenClassicMixer(App app) { Open(app, "sndvol.exe", L.T("Windows-Lautstärkemixer", "Windows volume mixer")); }
        public static void OpenDisplaySettings(App app) { Open(app, "ms-settings:display", L.T("Anzeigeeinstellungen", "Display settings")); }

        public static void OpenRecordingDevices(App app)
        {
            app.StartProcess(new ProcessStartInfo("control.exe", "mmsys.cpl,,1") { UseShellExecute = true }, L.T("Aufnahmegeräte", "Recording devices"));
        }

        public static void OpenRecycleBin(App app)
        {
            app.StartProcess(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder") { UseShellExecute = true }, Bin.Name);
        }

        /// <summary>
        /// Whether the Recycle Bin holds something, the way the desktop icon knows it: Windows notes the current icon
        /// in the registry whenever the bin fills or empties. Reading that wakes no sleeping drive. Null if unknown.
        /// </summary>
        public static bool? ReadBinFull()
        {
            const string clsid = @"CLSID\{645FF040-5081-101B-9F08-00AA002F954E}\DefaultIcon";
            foreach (var root in new[] { Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\" + clsid), Registry.ClassesRoot.OpenSubKey(clsid) })
            {
                if (root == null) continue;
                using (root)
                {
                    string cur = root.GetValue("") as string, full = root.GetValue("full") as string, empty = root.GetValue("empty") as string;
                    if (cur == null) continue;
                    if (full != null && string.Equals(cur, full, StringComparison.OrdinalIgnoreCase)) return true;
                    if (empty != null && string.Equals(cur, empty, StringComparison.OrdinalIgnoreCase)) return false;
                }
            }
            return null;
        }

        /// <summary>Glyph of the Segoe MDL2 Assets font for a volume: muted, silent, low, medium, loud.</summary>
        public static string VolumeGlyph(float v, bool mute)
        {
            if (mute) return "\uE74F";
            switch (LevelOf(v)) { case 0: return "\uE992"; case 1: return "\uE993"; case 2: return "\uE994"; default: return "\uE995"; }
        }

        public static string DeviceGlyph(int formFactor)
        {
            switch (formFactor)
            {
                case 3: return "\uE7F6";        // headphones
                case 5: return "\uE95B";        // headset
                case 9: return "\uE7F4";        // monitor or TV
                default: return "\uE7F5";       // speakers
            }
        }
    }

    /// <summary>Places a popup next to its icon in the bar (above, below or beside it, by the edge the bar sits on).</summary>
    internal static class PopupPlacement
    {
        /// <summary>screen: where a popup without an anchor goes (null: the screen with the mouse).</summary>
        public static Rectangle Place(App app, Rectangle anchor, Size s, Screen screen = null)
        {
            int gap = app.S(6), x, y;
            if (anchor.IsEmpty)
            {
                // opened from the search: where Windows shows its own volume flyout
                Rectangle w = (screen ?? Screen.FromPoint(Cursor.Position)).WorkingArea;
                s.Height = Math.Min(s.Height, w.Height - 2 * gap);
                return new Rectangle(w.Right - s.Width - app.S(12), w.Bottom - s.Height - app.S(12), s.Width, s.Height);
            }
            Screen scr = Screen.FromRectangle(anchor);
            Rectangle wa = scr.WorkingArea, b = scr.Bounds;
            s.Height = Math.Min(s.Height, wa.Height - 2 * gap);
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
            x = Math.Max(b.Left + gap, Math.Min(x, b.Right - s.Width - gap));
            y = Math.Max(b.Top + gap, Math.Min(y, b.Bottom - s.Height - gap));
            return new Rectangle(x, y, s.Width, s.Height);
        }
    }
}
