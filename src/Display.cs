using System;
using System.Collections.Generic;
using System.Drawing;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace ToolRow
{
    /// <summary>A screen as the brightness popup shows it.</summary>
    public class MonitorInfo
    {
        public string Device;           // "\\.\DISPLAY1": identifies the screen when setting
        public string Name;             // "DELL U4320Q"
        public string Detail;           // "main display", "left" … (grey, after the name)
        public Rectangle Bounds;
        public bool Primary, Builtin;   // Builtin: the screen of a laptop
        /// <summary>0..100, or -1 when the brightness cannot be set (DDC/CI switched off in the monitor's menu, a TV …).</summary>
        public int Brightness = -1;

        internal MonitorInfo Copy() { return (MonitorInfo)MemberwiseClone(); }
    }

    /// <summary>
    /// Screen brightness: external monitors through DDC/CI (the same setting as the monitor's own buttons), the built-in
    /// screen of a laptop through WMI. Both are slow (a monitor answers in 40 ms up to a few hundred), so all of it runs on
    /// one worker thread: reading on request, setting through a queue that keeps only the newest value per screen.
    /// The UI thread only sees copies (Monitors), handed over with app.Post.
    /// </summary>
    public sealed class Displays
    {
        // Handle: a physical monitor handle is a small number counted from 0, so Ddc says whether it is there
        // Raw/RawHandle: the monitor's handle even when it does not answer for the brightness (for the input)
        class Phys { public bool Ddc; public IntPtr Handle; public int Min, Max; public string Wmi; public bool Raw; public IntPtr RawHandle; }

        readonly App app;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly object sync = new object();
        readonly Dictionary<string, int> pendingSet = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly List<Action> waiting = new List<Action>();
        readonly List<Action> jobs = new List<Action>();
        bool pendingRefresh;
        int pendingNudge;

        // worker thread only
        readonly List<PHYSICAL_MONITOR[]> open = new List<PHYSICAL_MONITOR[]>();
        Dictionary<string, Phys> phys = new Dictionary<string, Phys>(StringComparer.OrdinalIgnoreCase);
        List<MonitorInfo> current;

        /// <summary>The screens as last read (UI thread); null until the first read has finished.</summary>
        public List<MonitorInfo> Monitors { get; private set; }

        public Displays(App app)
        {
            this.app = app;
            var t = new Thread(Worker) { IsBackground = true, Name = "ToolRow.Displays" };
            t.Start();
        }

        /// <summary>Reads all screens again; done runs on the UI thread afterwards.</summary>
        public void Refresh(Action done)
        {
            lock (sync) { pendingRefresh = true; if (done != null) waiting.Add(done); }
            wake.Set();
        }

        /// <summary>Sets one screen (from a slider). The copy the UI holds changes at once, the monitor follows.</summary>
        public void Set(MonitorInfo m, int value)
        {
            value = Math.Max(0, Math.Min(100, value));
            m.Brightness = value;
            lock (sync) pendingSet[m.Device] = value;
            wake.Set();
        }

        /// <summary>The mouse wheel over the bar icon: every screen that can be set, 5 % per notch.</summary>
        public void Nudge(int notches, Action done)
        {
            lock (sync) { pendingNudge += notches; if (done != null) waiting.Add(done); }
            wake.Set();
        }

        /// <summary>Runs work on the monitor thread (it may use the *Now methods), then done on the UI thread.</summary>
        public void Job(Action work, Action done)
        {
            lock (sync)
                jobs.Add(() =>
                {
                    try { work(); }
                    catch (Exception ex) { App.Log("Displays: " + ex.GetType().Name + ": " + ex.Message); }
                    if (done != null && app != null) app.Post(done);
                });
            wake.Set();
        }

        void Worker()
        {
            while (true)
            {
                wake.WaitOne();
                while (true)
                {
                    bool refresh; int nudge; Dictionary<string, int> sets; List<Action> done, work;
                    lock (sync)
                    {
                        refresh = pendingRefresh || (current == null && (pendingNudge != 0 || pendingSet.Count > 0));
                        nudge = pendingNudge;
                        sets = new Dictionary<string, int>(pendingSet, StringComparer.OrdinalIgnoreCase);
                        done = new List<Action>(waiting);
                        work = new List<Action>(jobs);
                        pendingRefresh = false; pendingNudge = 0; pendingSet.Clear(); waiting.Clear(); jobs.Clear();
                    }
                    if (!refresh && nudge == 0 && sets.Count == 0 && done.Count == 0 && work.Count == 0) break;
                    try
                    {
                        if (refresh) current = ReadAll();
                        foreach (var kv in sets) Apply(kv.Key, kv.Value);
                        if (nudge != 0)
                            foreach (var m in current)
                                if (m.Brightness >= 0) Apply(m.Device, Math.Max(0, Math.Min(100, (m.Brightness + nudge * 5) / 5 * 5)));
                    }
                    catch (Exception ex) { App.Log("Brightness: " + ex.GetType().Name + ": " + ex.Message); }
                    foreach (var j in work) j();
                    if (refresh || nudge != 0 || done.Count > 0)
                    {
                        var snapshot = new List<MonitorInfo>();
                        if (current != null) foreach (var m in current) snapshot.Add(m.Copy());
                        if (app != null)
                            app.Post(() =>
                            {
                                Monitors = snapshot;
                                foreach (var a in done) try { a(); } catch (Exception ex) { App.Log("Brightness: " + ex.Message); }
                            });
                    }
                }
            }
        }

        void Apply(string device, int value)
        {
            Phys p;
            if (!phys.TryGetValue(device, out p)) return;
            if (p.Ddc)
            {
                uint v = (uint)(p.Min + (p.Max - p.Min) * value / 100);
                if (!SetVCPFeature(p.Handle, VCP_LUMINANCE, v))
                {
                    Thread.Sleep(60);
                    if (!SetVCPFeature(p.Handle, VCP_LUMINANCE, v)) return;
                }
            }
            else if (p.Wmi != null)
            {
                if (!WmiSet(p.Wmi, value)) return;
            }
            else return;
            if (current != null) foreach (var m in current) if (string.Equals(m.Device, device, StringComparison.OrdinalIgnoreCase)) m.Brightness = value;
        }

        // ------------------------------------------------------------------ reading

        /// <summary>All screens, left to right, with their brightness where it can be read (worker thread; also tools and tests).</summary>
        internal List<MonitorInfo> ReadAll()
        {
            foreach (var a in open) try { DestroyPhysicalMonitors((uint)a.Length, a); } catch { }
            open.Clear();
            phys = new Dictionary<string, Phys>(StringComparer.OrdinalIgnoreCase);
            var names = MonitorNames.Read();
            List<KeyValuePair<string, int>> wmi = null;   // read only when a screen has no DDC/CI
            var list = new List<MonitorInfo>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (hmon, hdc, rc, data) =>
            {
                var mi = new MONITORINFOEX { cb = Marshal.SizeOf(typeof(MONITORINFOEX)) };
                if (!GetMonitorInfo(hmon, ref mi)) return true;
                var m = new MonitorInfo
                {
                    Device = mi.szDevice,
                    Bounds = Rectangle.FromLTRB(mi.left, mi.top, mi.right, mi.bottom),
                    Primary = (mi.dwFlags & 1) != 0
                };
                MonitorNames.Entry ne;
                names.TryGetValue(m.Device, out ne);
                if (ne != null) { m.Name = ne.Friendly; m.Builtin = ne.Internal; }
                var p = new Phys();
                uint n;
                if (GetNumberOfPhysicalMonitorsFromHMONITOR(hmon, out n) && n > 0)
                {
                    var arr = new PHYSICAL_MONITOR[n];
                    if (GetPhysicalMonitorsFromHMONITOR(hmon, n, arr))
                    {
                        open.Add(arr);
                        p.Raw = true; p.RawHandle = arr[0].hPhysicalMonitor;
                        int cur, max;
                        if (ReadVcp(arr[0].hPhysicalMonitor, out cur, out max))
                        {
                            p.Ddc = true; p.Handle = arr[0].hPhysicalMonitor; p.Min = 0; p.Max = max;
                            m.Brightness = (int)Math.Round(Math.Min(max, Math.Max(0, cur)) * 100.0 / max);
                        }
                        if (string.IsNullOrEmpty(m.Name) && !string.IsNullOrWhiteSpace(arr[0].szPhysicalMonitorDescription)
                            && arr[0].szPhysicalMonitorDescription.IndexOf("PnP", StringComparison.OrdinalIgnoreCase) < 0)
                            m.Name = arr[0].szPhysicalMonitorDescription.Trim();
                    }
                }
                if (!p.Ddc)
                {
                    // no DDC/CI: perhaps the built-in screen of a laptop, which Windows dims itself
                    if (wmi == null) wmi = WmiRead();
                    string inst = WmiMatch(wmi, ne, wmi.Count);
                    if (inst != null)
                    {
                        p.Wmi = inst;
                        m.Builtin = true;
                        foreach (var kv in wmi) if (kv.Key == inst) m.Brightness = kv.Value;
                    }
                }
                phys[m.Device] = p;
                list.Add(m);
                return true;
            }, IntPtr.Zero);
            list.Sort((a, b) => a.Bounds.X != b.Bounds.X ? a.Bounds.X.CompareTo(b.Bounds.X) : a.Bounds.Y.CompareTo(b.Bounds.Y));
            Name(list);
            return list;
        }

        /// <summary>Fills in missing names and tells screens of the same model apart by where they stand.</summary>
        static void Name(List<MonitorInfo> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                if (string.IsNullOrEmpty(m.Name))
                    m.Name = m.Builtin ? L.T("Integrierter Bildschirm", "Built-in display") : L.T("Bildschirm ", "Display ") + (i + 1);
                m.Detail = m.Primary ? L.T("Hauptbildschirm", "Main display") : null;
            }
            for (int i = 0; i < list.Count; i++)
            {
                var same = list.FindAll(o => o.Name == list[i].Name);
                if (same.Count < 2) continue;
                int k = same.IndexOf(list[i]);
                string where = same.Count == 2 ? (k == 0 ? L.T("links", "left") : L.T("rechts", "right"))
                    : k == 0 ? L.T("links", "left") : k == same.Count - 1 ? L.T("rechts", "right")
                    : same.Count == 3 ? L.T("Mitte", "middle") : (k + 1) + L.T(". von links", " from the left");
                list[i].Detail = list[i].Detail == null ? where : where + "  ·  " + list[i].Detail;
            }
        }

        /// <summary>
        /// Brightness (VCP code 0x10) straight from the monitor. Another program talking to the monitor at the same
        /// moment (a monitor manager such as Dell Display Manager) makes single requests fail, so it tries three times.
        /// The high-level GetMonitorBrightness would first parse the monitor's capability list, which some monitors get wrong.
        /// </summary>
        static bool ReadVcp(IntPtr h, out int cur, out int max)
        {
            cur = max = 0;
            for (int i = 0; i < 3; i++)
            {
                if (i > 0) Thread.Sleep(60);
                uint c, m;
                if (GetVCPFeatureAndVCPFeatureReply(h, VCP_LUMINANCE, IntPtr.Zero, out c, out m) && m > 0) { cur = (int)c; max = (int)m; return true; }
            }
            return false;
        }

        // ------------------------------------------------------------------ input (VCP 0x60)

        /// <summary>
        /// All screens with the input they show (monitor thread, inside Job). Reads the screens again, since a switch
        /// may have made the monitor drop off and come back. Asks the monitors whose keys are not in capsKnown for their
        /// list of inputs (a second or two each).
        /// </summary>
        internal List<InputScreen> ReadInputsNow(ICollection<string> capsKnown)
        {
            current = ReadAll();
            var list = new List<InputScreen>();
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in current)
            {
                var s = new InputScreen { Device = m.Device, Name = m.Name, Detail = m.Detail, Builtin = m.Builtin };
                int c;
                seen.TryGetValue(m.Name, out c);
                seen[m.Name] = ++c;
                s.Key = c == 1 ? m.Name : m.Name + " #" + c;
                Phys p;
                if (!m.Builtin && phys.TryGetValue(m.Device, out p) && p.Raw)
                {
                    uint cur, max;
                    for (int i = 0; i < 3 && !s.Ddc; i++)
                    {
                        if (i > 0) Thread.Sleep(60);
                        if (GetVCPFeatureAndVCPFeatureReply(p.RawHandle, VCP_INPUT, IntPtr.Zero, out cur, out max)) { s.Ddc = true; s.Current = (int)(cur & 0xFF); }  // Dell: 0x0F0F for 0x0F
                    }
                    if (!s.Ddc) s.Ddc = p.Ddc;
                    if (s.Ddc && !capsKnown.Contains(s.Key)) { s.CapsRead = true; s.Caps = ReadCaps(p.RawHandle); }
                }
                list.Add(s);
            }
            return list;
        }

        /// <summary>Switches a screen to an input (monitor thread, inside Job). Reads the screens again once if the handle has gone stale.</summary>
        internal bool SetInputNow(string device, int value)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (attempt > 0 || current == null) current = ReadAll();
                Phys p;
                if (!phys.TryGetValue(device, out p) || !p.Raw) continue;
                // a monitor may stop answering while it switches: a "no" is tried again
                for (int i = 0; i < 3; i++)
                {
                    if (i > 0) Thread.Sleep(120);
                    if (SetVCPFeature(p.RawHandle, VCP_INPUT, (uint)value)) return true;
                }
            }
            return false;
        }

        static List<int> ReadCaps(IntPtr h)
        {
            for (int i = 0; i < 2; i++)
            {
                if (i > 0) Thread.Sleep(200);
                uint len;
                if (!GetCapabilitiesStringLength(h, out len) || len == 0) continue;
                var sb = new System.Text.StringBuilder((int)len + 1);
                if (CapabilitiesRequestAndCapabilitiesReply(h, sb, len)) return InputNames.ParseCaps(sb.ToString());
            }
            return null;
        }

        // ------------------------------------------------------------------ WMI (laptops)

        static List<KeyValuePair<string, int>> WmiRead()
        {
            var l = new List<KeyValuePair<string, int>>();
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"))
                using (var res = s.Get())
                    foreach (ManagementObject o in res)
                        using (o) l.Add(new KeyValuePair<string, int>((string)o["InstanceName"], Convert.ToInt32(o["CurrentBrightness"])));
            }
            catch { }   // desktops: "not supported"
            return l;
        }

        /// <summary>The WMI instance of a screen: by its device path, or the only one there is for the only built-in screen.</summary>
        static string WmiMatch(List<KeyValuePair<string, int>> wmi, MonitorNames.Entry ne, int count)
        {
            if (wmi.Count == 0) return null;
            if (ne != null && !string.IsNullOrEmpty(ne.DevicePath))
            {
                // \\?\DISPLAY#BOE0747#4&2d3c4c4b&0&UID8388688#{e6f07b5f-…}  →  DISPLAY\BOE0747\4&2d3c4c4b&0&UID8388688
                string p = ne.DevicePath;
                if (p.StartsWith(@"\\?\")) p = p.Substring(4);
                int g = p.IndexOf("#{", StringComparison.Ordinal);
                if (g > 0) p = p.Substring(0, g);
                p = p.Replace('#', '\\');
                foreach (var kv in wmi) if (kv.Key != null && kv.Key.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return kv.Key;
            }
            if (count == 1 && ne != null && ne.Internal) return wmi[0].Key;
            return null;
        }

        static bool WmiSet(string instance, int value)
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods"))
                using (var res = s.Get())
                    foreach (ManagementObject o in res)
                        using (o)
                            if (string.Equals((string)o["InstanceName"], instance, StringComparison.OrdinalIgnoreCase))
                            {
                                o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)value });
                                return true;
                            }
            }
            catch (Exception ex) { App.Log("Brightness (WMI): " + ex.Message); }
            return false;
        }

        // ------------------------------------------------------------------ Win32

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PHYSICAL_MONITOR
        {
            public IntPtr hPhysicalMonitor;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szPhysicalMonitorDescription;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFOEX
        {
            public int cb;
            public int left, top, right, bottom;
            public int wleft, wtop, wright, wbottom;
            public int dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
        }

        delegate bool MonitorEnumProc(IntPtr hmon, IntPtr hdc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hmon, ref MONITORINFOEX mi);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr hmon, out uint count);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr hmon, uint count, [Out] PHYSICAL_MONITOR[] monitors);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR[] monitors);
        const byte VCP_LUMINANCE = 0x10;
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, IntPtr type, out uint cur, out uint max);
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
        const byte VCP_INPUT = 0x60;
        [DllImport("dxva2.dll", SetLastError = true)] static extern bool GetCapabilitiesStringLength(IntPtr h, out uint len);
        [DllImport("dxva2.dll", SetLastError = true, CharSet = CharSet.Ansi)] static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr h, System.Text.StringBuilder caps, uint len);
    }

    /// <summary>The names Windows shows for the screens ("DELL U4320Q"), by GDI device name (\\.\DISPLAY1).</summary>
    internal static class MonitorNames
    {
        public class Entry { public string Friendly, DevicePath; public bool Internal; }

        public static Dictionary<string, Entry> Read()
        {
            var d = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            try
            {
                uint np, nm;
                if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0) return d;
                var paths = new PATH_INFO[np];
                var modes = new MODE_INFO[nm];
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return d;
                for (int i = 0; i < np; i++)
                {
                    var src = new SOURCE_NAME();
                    src.header.type = 1;                    // DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME
                    src.header.size = Marshal.SizeOf(typeof(SOURCE_NAME));
                    src.header.adapterLow = paths[i].srcAdapterLow; src.header.adapterHigh = paths[i].srcAdapterHigh;
                    src.header.id = paths[i].srcId;
                    if (DisplayConfigGetDeviceInfo(ref src) != 0) continue;
                    var tgt = new TARGET_NAME();
                    tgt.header.type = 2;                    // DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME
                    tgt.header.size = Marshal.SizeOf(typeof(TARGET_NAME));
                    tgt.header.adapterLow = paths[i].tgtAdapterLow; tgt.header.adapterHigh = paths[i].tgtAdapterHigh;
                    tgt.header.id = paths[i].tgtId;
                    if (DisplayConfigGetDeviceInfo(ref tgt) != 0) continue;
                    d[src.viewGdiDeviceName] = new Entry
                    {
                        Friendly = string.IsNullOrWhiteSpace(tgt.monitorFriendlyDeviceName) ? null : tgt.monitorFriendlyDeviceName.Trim(),
                        DevicePath = tgt.monitorDevicePath,
                        Internal = tgt.outputTechnology == 0x80000000 || tgt.outputTechnology == 11 || tgt.outputTechnology == 13  // internal, embedded DisplayPort, UDI embedded
                    };
                }
            }
            catch (Exception ex) { App.Log("Display names: " + ex.Message); }
            return d;
        }

        const uint QDC_ONLY_ACTIVE_PATHS = 2;

        [StructLayout(LayoutKind.Sequential)]
        struct PATH_INFO
        {
            public uint srcAdapterLow; public int srcAdapterHigh; public uint srcId, srcModeIdx, srcStatus;
            public uint tgtAdapterLow; public int tgtAdapterHigh; public uint tgtId, tgtModeIdx, outputTechnology, rotation, scaling,
                refreshNum, refreshDen, scanLine; public int targetAvailable; public uint tgtStatus;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential, Size = 64)]
        struct MODE_INFO { public uint infoType; }

        [StructLayout(LayoutKind.Sequential)]
        struct HEADER { public int type, size; public uint adapterLow; public int adapterHigh; public uint id; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SOURCE_NAME
        {
            public HEADER header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct TARGET_NAME
        {
            public HEADER header;
            public uint flags, outputTechnology;
            public ushort edidManufactureId, edidProductCodeId;
            public uint connectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
        }

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);
        [DllImport("user32.dll")]
        static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PATH_INFO[] paths, ref uint numModes, [Out] MODE_INFO[] modes, IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME req);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TARGET_NAME req);
    }

    /// <summary>
    /// The Windows night light. Windows keeps its on/off state in a small binary record in the registry and applies a
    /// change as soon as the record changes (the same way the switch in the action center does). The record is not
    /// documented; ToolRow only touches it when it has exactly the expected shape, and otherwise opens the settings.
    /// </summary>
    public static class NightLight
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\"
            + @"default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

        /// <summary>On or off; null when Windows has no night light here (never set up, or a record ToolRow does not know).</summary>
        public static bool? Read()
        {
            byte[] d = Load();
            int lenAt, body;
            if (d == null || !Parse(d, out lenAt, out body)) return null;
            return IsOn(d, body);
        }

        /// <summary>Switches the night light; false when that is not possible here.</summary>
        public static bool Set(bool on)
        {
            try
            {
                byte[] d = Load();
                if (d == null) return false;
                byte[] n = Toggle(d, on, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                if (n == null) return false;
                if (n != d) using (var k = Registry.CurrentUser.OpenSubKey(Key, true)) { if (k == null) return false; k.SetValue("Data", n, RegistryValueKind.Binary); }
                return true;
            }
            catch (Exception ex) { App.Log("Night light: " + ex.Message); return false; }
        }

        public static void OpenSettings(App app)
        {
            app.StartProcess(new System.Diagnostics.ProcessStartInfo("ms-settings:nightlight") { UseShellExecute = true }, L.T("Nachtmodus", "Night light"));
        }

        static byte[] Load()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k == null ? null : k.GetValue("Data") as byte[]; }
            catch { return null; }
        }

        // The record (all numbers as in the bytes):
        //   43 42 01 00  0A 02 01 00  2A 06 <time of the change, unix seconds as varint>  2A 2B 0E <length of the inner record>
        //   inner: 43 42 01 00  [10 00 when on]  D0 0A 02 …   then 00 00 00
        static bool Parse(byte[] d, out int lenAt, out int body)
        {
            lenAt = body = -1;
            if (d.Length < 24 || d[0] != 0x43 || d[1] != 0x42 || d[2] != 0x01 || d[3] != 0x00) return false;
            if (d[4] != 0x0A || d[5] != 0x02 || d[6] != 0x01 || d[7] != 0x00 || d[8] != 0x2A || d[9] != 0x06) return false;
            int i = 10;
            while (i < d.Length && (d[i] & 0x80) != 0) i++;
            i++;
            if (i + 8 > d.Length || d[i] != 0x2A || d[i + 1] != 0x2B || d[i + 2] != 0x0E) return false;
            lenAt = i + 3;
            int inner = lenAt + 1, len = d[lenAt];
            if (len >= 0x80 || inner + len > d.Length || len < 6) return false;
            if (d[inner] != 0x43 || d[inner + 1] != 0x42 || d[inner + 2] != 0x01 || d[inner + 3] != 0x00) return false;
            body = inner + 4;
            return true;
        }

        static bool IsOn(byte[] d, int body) { return d[body] == 0x10 && d[body + 1] == 0x00; }

        /// <summary>The record with the night light on or off and a new change time; the same array when nothing changes; null if unknown.</summary>
        internal static byte[] Toggle(byte[] d, bool on, long now)
        {
            int lenAt, body;
            if (!Parse(d, out lenAt, out body)) return null;
            bool was = IsOn(d, body);
            if (was == on) return d;
            long old = 0;
            for (int i = 10, shift = 0; i < lenAt - 3 && shift < 63; i++, shift += 7) old |= (long)(d[i] & 0x7F) << shift;
            long t = Math.Max(now, old + 1);
            int inner = lenAt + 1, len = d[lenAt], newLen = len + (on ? 2 : -2);
            var o = new List<byte>(d.Length + 2);
            for (int i = 0; i < 10; i++) o.Add(d[i]);
            do { byte b = (byte)(t & 0x7F); t >>= 7; o.Add(t != 0 ? (byte)(b | 0x80) : b); } while (t != 0);
            o.Add(0x2A); o.Add(0x2B); o.Add(0x0E); o.Add((byte)newLen);
            o.Add(0x43); o.Add(0x42); o.Add(0x01); o.Add(0x00);
            if (on) { o.Add(0x10); o.Add(0x00); }
            for (int i = body + (was ? 2 : 0); i < d.Length; i++) o.Add(d[i]);
            return o.ToArray();
        }
    }
}
