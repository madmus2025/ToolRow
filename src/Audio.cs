using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace ToolRow
{
    /// <summary>An output device as the mixer lists it.</summary>
    public class AudioDevice
    {
        public string Id, Name;
        /// <summary>Endpoint form factor: 1 speakers, 3 headphones, 5 headset, 9 monitor/TV (HDMI), others as speakers.</summary>
        public int FormFactor;
    }

    /// <summary>One row of the mixer: all audio sessions of one program (or the system sounds).</summary>
    public class AudioApp
    {
        public string Key, Name, ExePath;
        public bool System;
        public float Volume, Peak;
        public bool Mute;
        internal readonly List<AudioSession> Sessions = new List<AudioSession>();
    }

    internal class AudioSession
    {
        public IAudioSessionControl2 Control;
        public ISimpleAudioVolume Volume;
        public IAudioMeterInformation Meter;
    }

    /// <summary>
    /// The Windows Core Audio API (the same one the Windows mixer uses): the default output device with its volume,
    /// the other output devices, and the volume of every program that plays sound. All calls come from the UI thread;
    /// the audio objects are free-threaded. Every call can fail while Windows restarts its audio service, so callers
    /// get "no device" instead of an exception.
    /// </summary>
    public sealed class Audio
    {
        const int eRender = 0, eConsole = 0, eMultimedia = 1, DEVICE_STATE_ACTIVE = 1, CLSCTX_ALL = 23, STGM_READ = 0;
        static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static readonly Guid IID_IAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        static readonly Guid IID_IAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");
        /// <summary>Marks the changes ToolRow makes itself.</summary>
        static Guid eventContext = new Guid("6C0B3C1E-7A4F-4D55-9A5E-2F1D9A3E7B10");

        IMMDeviceEnumerator enumerator;
        IMMDevice device;
        IAudioEndpointVolume endpoint;
        IAudioMeterInformation endpointMeter;
        IAudioSessionManager2 sessions;
        readonly Dictionary<int, string> exeOfPid = new Dictionary<int, string>();
        readonly Dictionary<string, string> nameOfExe = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The default output device, or null when there is none (or the audio service is not running).</summary>
        public string DeviceId { get; private set; }
        public string DeviceName { get; private set; }
        public int DeviceFormFactor { get; private set; }
        public bool HasDevice { get { return endpoint != null; } }
        /// <summary>Master volume of the default device, 0..1 as the Windows volume slider shows it.</summary>
        public float Volume { get; private set; }
        public bool Mute { get; private set; }

        IMMDeviceEnumerator Enumerator
        {
            get
            {
                if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                return enumerator;
            }
        }

        /// <summary>Follows the default output device and reads its volume. True if the device, volume or mute changed.</summary>
        public bool Poll()
        {
            string oldId = DeviceId; float oldVol = Volume; bool oldMute = Mute;
            try
            {
                IMMDevice d;
                string id = null;
                if (Enumerator.GetDefaultAudioEndpoint(eRender, eMultimedia, out d) == 0 && d != null && d.GetId(out id) == 0 && id != null)
                {
                    if (id != DeviceId || endpoint == null) Attach(d, id);
                }
                else Detach();
                if (endpoint != null)
                {
                    float v; bool m;
                    if (endpoint.GetMasterVolumeLevelScalar(out v) == 0) Volume = Clamp(v);
                    if (endpoint.GetMute(out m) == 0) Mute = m;
                }
            }
            catch (Exception ex)
            {
                // the audio service went away: start over with a new enumerator next time
                App.Log("Audio: " + ex.GetType().Name + ": " + ex.Message);
                Detach();
                enumerator = null;
            }
            return oldId != DeviceId || Math.Abs(oldVol - Volume) > 0.001f || oldMute != Mute;
        }

        void Attach(IMMDevice d, string id)
        {
            Detach();
            object o;
            Guid iid = IID_IAudioEndpointVolume;
            if (d.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) != 0) return;
            device = d;
            endpoint = (IAudioEndpointVolume)o;
            iid = IID_IAudioMeterInformation;
            if (d.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) == 0) endpointMeter = (IAudioMeterInformation)o;
            iid = IID_IAudioSessionManager2;
            if (d.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) == 0) sessions = (IAudioSessionManager2)o;
            DeviceId = id;
            int ff;
            DeviceName = ReadDeviceName(d, out ff) ?? L.T("Ausgabegerät", "Output device");
            DeviceFormFactor = ff;
        }

        void Detach()
        {
            device = null; endpoint = null; endpointMeter = null; sessions = null;
            DeviceId = null; DeviceName = null; DeviceFormFactor = 0;
        }

        public void SetVolume(float v)
        {
            if (endpoint == null) return;
            try
            {
                v = Clamp(v);
                endpoint.SetMasterVolumeLevelScalar(v, ref eventContext);
                Volume = v;
                if (Mute && v > 0) SetMute(false);
            }
            catch { }
        }

        public void SetMute(bool m)
        {
            if (endpoint == null) return;
            try { endpoint.SetMute(m, ref eventContext); Mute = m; } catch { }
        }

        /// <summary>Current level of the default device, 0..1 (what is playing right now).</summary>
        public float Peak()
        {
            float p = 0;
            try { if (endpointMeter != null) endpointMeter.GetPeakValue(out p); } catch { }
            return Clamp(p);
        }

        // ------------------------------------------------------------------ devices

        /// <summary>All active output devices, sorted by name.</summary>
        public List<AudioDevice> Devices()
        {
            var list = new List<AudioDevice>();
            try
            {
                IMMDeviceCollection col;
                if (Enumerator.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out col) != 0 || col == null) return list;
                int n;
                col.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IMMDevice d; string id;
                    if (col.Item(i, out d) != 0 || d == null || d.GetId(out id) != 0) continue;
                    int ff;
                    list.Add(new AudioDevice { Id = id, Name = ReadDeviceName(d, out ff) ?? id, FormFactor = ff });
                }
            }
            catch { }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        /// <summary>Makes a device the default output, like "Set as default" in the Windows sound settings.</summary>
        public bool SetDefaultDevice(string id)
        {
            try
            {
                var pc = (IPolicyConfig)new PolicyConfigCom();
                int a = pc.SetDefaultEndpoint(id, eConsole);
                int b = pc.SetDefaultEndpoint(id, eMultimedia);
                Poll();
                return a == 0 && b == 0;
            }
            catch (Exception ex)
            {
                App.Log("Audio: setting the default device failed: " + ex.Message);
                return false;
            }
        }

        static readonly PROPERTYKEY PKEY_Device_FriendlyName = new PROPERTYKEY(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
        static readonly PROPERTYKEY PKEY_AudioEndpoint_FormFactor = new PROPERTYKEY(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);

        internal static string ReadDeviceName(IMMDevice d, out int formFactor)
        {
            formFactor = 0;
            try
            {
                IPropertyStore ps;
                if (d.OpenPropertyStore(STGM_READ, out ps) != 0 || ps == null) return null;
                string name = null;
                PROPVARIANT v;
                PROPERTYKEY k = PKEY_Device_FriendlyName;
                if (ps.GetValue(ref k, out v) == 0)
                {
                    if (v.vt == 31 /* VT_LPWSTR */ && v.p != IntPtr.Zero) name = Marshal.PtrToStringUni(v.p);
                    PropVariantClear(ref v);
                }
                k = PKEY_AudioEndpoint_FormFactor;
                if (ps.GetValue(ref k, out v) == 0)
                {
                    if (v.vt == 19 /* VT_UI4 */) formFactor = (int)(v.p.ToInt64() & 0xFFFFFFFF);
                    PropVariantClear(ref v);
                }
                return name;
            }
            catch { return null; }
        }

        // ------------------------------------------------------------------ programs

        /// <summary>The programs that play (or played) sound on the default device, one entry per program.</summary>
        public List<AudioApp> Apps()
        {
            var result = new List<AudioApp>();
            var byKey = new Dictionary<string, AudioApp>(StringComparer.OrdinalIgnoreCase);
            if (sessions == null) return result;
            try
            {
                IAudioSessionEnumerator en;
                if (sessions.GetSessionEnumerator(out en) != 0 || en == null) return result;
                int n;
                en.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    object o;
                    if (en.GetSession(i, out o) != 0 || o == null) continue;
                    var ctl = o as IAudioSessionControl2;
                    if (ctl == null) continue;
                    int state;
                    if (ctl.GetState(out state) != 0 || state == 2 /* expired */) continue;
                    bool system = ctl.IsSystemSoundsSession() == 0;
                    int pid;
                    ctl.GetProcessId(out pid);
                    string exe = system || pid == 0 ? null : ExeOf(pid);
                    if (!system && pid != 0 && exe == null && !ProcessRuns(pid)) continue;
                    string key = system ? "system" : exe ?? ("pid:" + pid);
                    AudioApp app;
                    if (!byKey.TryGetValue(key, out app))
                    {
                        app = new AudioApp { Key = key, System = system, ExePath = exe, Name = NameOf(ctl, system, exe, pid) };
                        byKey[key] = app;
                        result.Add(app);
                    }
                    var s = new AudioSession { Control = ctl, Volume = o as ISimpleAudioVolume, Meter = o as IAudioMeterInformation };
                    if (s.Volume == null) continue;
                    float v; bool m;
                    if (s.Volume.GetMasterVolume(out v) != 0) v = 1;
                    if (s.Volume.GetMute(out m) != 0) m = false;
                    // a program with several sessions shows the loudest one, and counts as muted only when all are
                    if (app.Sessions.Count == 0) { app.Volume = Clamp(v); app.Mute = m; }
                    else { app.Volume = Math.Max(app.Volume, Clamp(v)); app.Mute = app.Mute && m; }
                    app.Sessions.Add(s);
                }
            }
            catch (Exception ex) { App.Log("Audio: reading the programs failed: " + ex.Message); }
            result.RemoveAll(a => a.Sessions.Count == 0);
            result.Sort((a, b) =>
            {
                if (a.System != b.System) return a.System ? -1 : 1;
                return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
            return result;
        }

        public void SetVolume(AudioApp a, float v)
        {
            v = Clamp(v);
            foreach (var s in a.Sessions)
                try
                {
                    s.Volume.SetMasterVolume(v, ref eventContext);
                    if (a.Mute && v > 0) s.Volume.SetMute(false, ref eventContext);
                }
                catch { }
            a.Volume = v;
            if (v > 0) a.Mute = false;
        }

        public void SetMute(AudioApp a, bool m)
        {
            foreach (var s in a.Sessions) try { s.Volume.SetMute(m, ref eventContext); } catch { }
            a.Mute = m;
        }

        public float Peak(AudioApp a)
        {
            float max = 0;
            foreach (var s in a.Sessions)
            {
                if (s.Meter == null) continue;
                float p;
                try { if (s.Meter.GetPeakValue(out p) == 0 && p > max) max = p; } catch { }
            }
            return Clamp(max);
        }

        string ExeOf(int pid)
        {
            string exe;
            if (exeOfPid.TryGetValue(pid, out exe)) return exe;
            exe = null;
            IntPtr h = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
            if (h != IntPtr.Zero)
            {
                try
                {
                    var sb = new StringBuilder(1024);
                    int len = sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref len)) exe = sb.ToString();
                }
                finally { CloseHandle(h); }
            }
            exeOfPid[pid] = exe;
            return exe;
        }

        static bool ProcessRuns(int pid)
        {
            try { using (var p = Process.GetProcessById(pid)) return !p.HasExited; }
            catch (ArgumentException) { return false; }
            catch { return true; }
        }

        string NameOf(IAudioSessionControl2 ctl, bool system, string exe, int pid)
        {
            if (system) return L.T("Systemsounds", "System sounds");
            string name = null;
            try { ctl.GetDisplayName(out name); } catch { }
            name = Indirect(name);
            if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
            if (exe != null)
            {
                if (nameOfExe.TryGetValue(exe, out name)) return name;
                try { name = FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch { name = null; }
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(exe);
                name = name.Trim();
                nameOfExe[exe] = name;
                return name;
            }
            try { using (var p = Process.GetProcessById(pid)) return p.ProcessName; } catch { }
            return L.T("Programm ", "Program ") + pid;
        }

        /// <summary>Resolves "@%SystemRoot%\System32\x.dll,-123" style names; plain names come back unchanged.</summary>
        static string Indirect(string s)
        {
            if (string.IsNullOrEmpty(s) || s[0] != '@') return s;
            var sb = new StringBuilder(512);
            return SHLoadIndirectString(s, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : null;
        }

        internal static float Clamp(float v) { return float.IsNaN(v) ? 0 : Math.Max(0f, Math.Min(1f, v)); }

        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(int access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string src, StringBuilder outBuf, int cch, IntPtr reserved);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT pv);
    }

    /// <summary>
    /// The microphones. Muting mutes every active recording device, so a call program that uses a different microphone
    /// than the Windows default goes quiet too; unmuting turns back on only the ones ToolRow muted (all, after a restart).
    /// The volume is that of the default microphone.
    /// </summary>
    public sealed class Microphones
    {
        const int eCapture = 1, eConsole = 0, DEVICE_STATE_ACTIVE = 1, CLSCTX_ALL = 23;
        static readonly Guid IID_IAudioEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        static Guid eventContext = new Guid("6C0B3C1E-7A4F-4D55-9A5E-2F1D9A3E7B10");

        IMMDeviceEnumerator enumerator;
        readonly Dictionary<string, IAudioEndpointVolume> endpoints = new Dictionary<string, IAudioEndpointVolume>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> mutedByUs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Number of active recording devices.</summary>
        public int Count { get; private set; }
        /// <summary>True when every microphone is muted: nobody can hear you.</summary>
        public bool Muted { get; private set; }
        public string DefaultName { get; private set; }
        /// <summary>Recording level of the default microphone, 0..1; -1 without one.</summary>
        public float Volume { get; private set; }
        public bool HasDevice { get { return Count > 0; } }

        /// <summary>Reads the devices and their state. True if the count, the muting or the volume changed.</summary>
        public bool Poll()
        {
            int oldCount = Count; bool oldMuted = Muted; float oldVol = Volume;
            try
            {
                if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int muted = 0;
                IMMDeviceCollection col;
                if (enumerator.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE, out col) == 0 && col != null)
                {
                    int n;
                    col.GetCount(out n);
                    for (int i = 0; i < n; i++)
                    {
                        IMMDevice d; string id;
                        if (col.Item(i, out d) != 0 || d == null || d.GetId(out id) != 0 || id == null) continue;
                        IAudioEndpointVolume ep;
                        if (!endpoints.TryGetValue(id, out ep))
                        {
                            object o;
                            Guid iid = IID_IAudioEndpointVolume;
                            if (d.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out o) != 0) continue;
                            ep = (IAudioEndpointVolume)o;
                            endpoints[id] = ep;
                        }
                        bool m;
                        if (ep.GetMute(out m) != 0) continue;
                        seen.Add(id);
                        if (m) muted++;
                    }
                }
                foreach (var id in new List<string>(endpoints.Keys)) if (!seen.Contains(id)) endpoints.Remove(id);
                mutedByUs.IntersectWith(seen);
                Count = seen.Count;
                Muted = Count > 0 && muted == Count;
                Volume = -1; DefaultName = null;
                IMMDevice def; string defId;
                if (Count > 0 && enumerator.GetDefaultAudioEndpoint(eCapture, eConsole, out def) == 0 && def != null && def.GetId(out defId) == 0)
                {
                    IAudioEndpointVolume ep; float v; int ff;
                    if (endpoints.TryGetValue(defId, out ep) && ep.GetMasterVolumeLevelScalar(out v) == 0) Volume = Audio.Clamp(v);
                    DefaultName = Audio.ReadDeviceName(def, out ff);
                }
            }
            catch (Exception ex)
            {
                App.Log("Microphones: " + ex.GetType().Name + ": " + ex.Message);
                endpoints.Clear(); enumerator = null;
                Count = 0; Muted = false; Volume = -1;
            }
            return oldCount != Count || oldMuted != Muted || Math.Abs(oldVol - Volume) > 0.001f;
        }

        public void SetMuted(bool mute)
        {
            if (Count == 0) return;
            bool restoreOurs = !mute && mutedByUs.Count > 0;
            foreach (var kv in endpoints)
            {
                try
                {
                    bool m;
                    if (kv.Value.GetMute(out m) != 0) continue;
                    if (mute && !m) { kv.Value.SetMute(true, ref eventContext); mutedByUs.Add(kv.Key); }
                    else if (!mute && m && (!restoreOurs || mutedByUs.Contains(kv.Key))) kv.Value.SetMute(false, ref eventContext);
                }
                catch { }
            }
            if (!mute) mutedByUs.Clear();
            Poll();
        }

        public void SetVolume(float v)
        {
            try
            {
                IMMDevice def; string defId; IAudioEndpointVolume ep;
                if (enumerator == null || enumerator.GetDefaultAudioEndpoint(eCapture, eConsole, out def) != 0 || def == null || def.GetId(out defId) != 0) return;
                if (!endpoints.TryGetValue(defId, out ep)) return;
                ep.SetMasterVolumeLevelScalar(Audio.Clamp(v), ref eventContext);
                Volume = Audio.Clamp(v);
            }
            catch { }
        }
    }

    // ---------------------------------------------------------------------- Core Audio interfaces
    // Only the methods up to the last one used are declared; the order must match the Windows headers.

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfigCom { }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPERTYKEY
    {
        public Guid fmtid; public int pid;
        public PROPERTYKEY(Guid g, int p) { fmtid = g; pid = p; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PROPVARIANT { public ushort vt; public ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int Item(int index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetAt(int index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(int channel, float db, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(int channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        // IAudioSessionManager
        [PreserveSig] int GetAudioSessionControl(IntPtr sessionGuid, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr sessionGuid, int flags, out IntPtr volume);
        // IAudioSessionManager2
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        // IAudioSessionControl
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid grouping);
        [PreserveSig] int SetGroupingParam(ref Guid grouping, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr notify);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr notify);
        // IAudioSessionControl2
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out int pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    /// <summary>Not part of the documented API, but stable since Windows 7: what the Sound control panel uses for "Set as default".</summary>
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr format);
        [PreserveSig] int GetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, int defaultFormat, IntPtr format);
        [PreserveSig] int ResetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id);
        [PreserveSig] int SetDeviceFormat([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, int defaultPeriod, IntPtr defaultP, IntPtr minP);
        [PreserveSig] int SetProcessingPeriod([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr period);
        [PreserveSig] int GetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
        [PreserveSig] int SetShareMode([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr mode);
        [PreserveSig] int GetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue([MarshalAs(UnmanagedType.LPWStr)] string id, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
