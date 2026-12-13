using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace ToolRow
{
    /// <summary>The tools built into ToolRow: what a click, the mouse wheel and the menu do, and what their icons show.</summary>
    public partial class App
    {
        /// <summary>The open popup of a tool (volume mixer or screen brightness), if any.</summary>
        public ToolPopup Flyout;
        /// <summary>Created when a volume mixer is on the bar or opened.</summary>
        public Audio Audio;
        public Microphones Mics;
        public Displays Displays;
        string binInfo;                 // "12 items · 340 MB" for the tooltip, read in the background
        DateTime binInfoTime;
        bool binQuerying;
        HashSet<ToolInfo> onBar = new HashSet<ToolInfo>();

        public void EnsureAudio() { if (Audio == null) Audio = new Audio(); }
        void EnsureMics() { if (Mics == null) Mics = new Microphones(); }
        public void EnsureDisplays() { if (Displays == null) Displays = new Displays(this); }

        public bool FlyoutIs(ToolInfo t) { return Flyout != null && !Flyout.IsDisposed && Flyout.Tool == t; }

        DockItem FindOnBar(ToolInfo t)
        {
            foreach (var kv in Store.AllLinks()) if (Tools.Of(kv.Key) == t) return kv.Key;
            return null;
        }

        /// <summary>
        /// Every second: follows what the icons on the bar show (volume, microphone, night light, Recycle Bin).
        /// Only the tools that are on the bar (or open) are looked at.
        /// </summary>
        void ToolTick()
        {
            var now = new HashSet<ToolInfo>();
            foreach (var kv in Store.AllLinks()) { var t = Tools.Of(kv.Key); if (t != null) now.Add(t); }
            onBar = now;
            if (now.Contains(Tools.Mixer) || FlyoutIs(Tools.Mixer)) { EnsureAudio(); if (Audio.Poll()) AudioChanged(); }
            if (now.Contains(Tools.Mic)) { EnsureMics(); if (Mics.Poll()) MicChanged(); }
            if (now.Contains(Tools.Night)) NightChanged(NightLight.Read());
            if (now.Contains(Tools.Bin)) BinChanged(Tools.ReadBinFull());
        }

        /// <summary>A tool icon changed its look: redraw the bar, an open group and the search.</summary>
        void ToolIconsChanged()
        {
            if (Dock != null) Dock.Panel.Invalidate();
            if (Popup != null && !Popup.IsDisposed) Popup.Panel.Invalidate();
            if (search != null && !search.IsDisposed && search.Visible) search.RefreshIcons();
        }

        /// <summary>Shows the new state in the tooltip of the icon under the mouse.</summary>
        void RefreshBarHint()
        {
            if (Dock != null && Dock.Visible) Dock.Panel.RefreshHint();
        }

        // ------------------------------------------------------------------ clicks

        /// <summary>A click on a tool in the bar: a popup opens or closes, the other tools do their job.</summary>
        public void ClickTool(DockItem it, Rectangle anchor)
        {
            var t = Tools.Of(it);
            if (t != null && t.Popup && FlyoutIs(t)) { CloseFlyout(); return; }
            RunTool(t, it, anchor);
        }

        /// <summary>Opens a tool, from the bar, the search or the command line (it may be null: the tool is not on the bar).</summary>
        public void RunTool(ToolInfo t, DockItem it, Rectangle anchor)
        {
            if (t == null)
            {
                // a tool of a newer ToolRow (synced data folder): keep the entry, but there is nothing to open here
                string name = it != null ? it.Name : "?";
                Notify(L.T(L.Q(name) + " gibt es erst in einer neueren Version von ToolRow.", L.Q(name) + " needs a newer version of ToolRow."), ToolTipIcon.Info);
                return;
            }
            if (t.Popup) OpenFlyout(t, it, anchor);
            else if (t == Tools.Mic) ToggleMic();
            else if (t == Tools.Night) ToggleNightLight();
            else if (t == Tools.Desktop) RunStaThread(Shell.ToggleDesktop);
            else if (t == Tools.Bin) Tools.OpenRecycleBin(this);
        }

        /// <summary>From the command line (ToolRow.exe /mixer, /mic …): a popup opens or closes, the others do their job.</summary>
        void CommandTool(ToolInfo t)
        {
            if (t.Popup && FlyoutIs(t)) { CloseFlyout(); return; }
            RunTool(t, null, Rectangle.Empty);
        }

        /// <summary>Opens the popup of a tool next to its icon. Without an anchor: at its icon in the bar (or its group), else bottom right.</summary>
        public void OpenFlyout(ToolInfo t, DockItem it, Rectangle anchor)
        {
            ClosePopup();
            Hint.HideHint();
            CloseFlyout();
            if (it == null) it = FindOnBar(t);
            if (anchor.IsEmpty && Settings.Visible && Dock != null) anchor = Dock.Panel.ScreenRectOf(it);
            FlyoutView view;
            if (t == Tools.Brightness) { EnsureDisplays(); view = new BrightnessView(this); }
            else if (t == Tools.Input) { EnsureDisplays(); view = new InputView(this); }
            else { EnsureAudio(); view = new MixerView(this); }
            Flyout = new ToolPopup(this, t, anchor, view);
            Flyout.Show();
        }

        public void CloseFlyout()
        {
            var f = Flyout;
            Flyout = null;
            if (f != null && !f.IsDisposed) f.Close();
        }

        static void RunStaThread(ThreadStart a)
        {
            var t = new Thread(() => { try { a(); } catch (Exception ex) { Log("Tool: " + ex.Message); } }) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        /// <summary>The mouse wheel over a tool icon. False if the tool has no use for it.</summary>
        public bool ToolWheel(ToolInfo t, int notches)
        {
            if (t == Tools.Mixer) { ChangeMasterVolume(notches); return true; }
            if (t == Tools.Mic) { ChangeMicVolume(notches); return true; }
            if (t == Tools.Brightness) { EnsureDisplays(); Displays.Nudge(notches, AfterBrightnessNudge); return true; }
            return false;
        }

        void AfterBrightnessNudge()
        {
            RefreshBarHint();
            if (FlyoutIs(Tools.Brightness)) { Flyout.View.Reload(); Flyout.View.Invalidate(); }
        }

        /// <summary>For the tooltip: "45 %", "muted", "2 items · 3 MB" … or null.</summary>
        public string ToolState(ToolInfo t)
        {
            if (t == Tools.Mixer) return MixerState();
            if (t == Tools.Mic)
            {
                EnsureMics();
                Mics.Poll();
                if (!Mics.HasDevice) return L.T("kein Mikrofon", "no microphone");
                if (Mics.Muted) return L.T("stumm", "muted");
                return L.T("an", "on") + (Mics.Volume >= 0 ? "  ·  " + (int)Math.Round(Mics.Volume * 100) + " %" : "");
            }
            if (t == Tools.Night)
            {
                bool? on = NightLight.Read();
                return on == null ? L.T("nicht eingerichtet", "not set up") : on.Value ? L.T("an", "on") : L.T("aus", "off");
            }
            if (t == Tools.Brightness) return BrightnessState();
            if (t == Tools.Input) return InputState();
            if (t == Tools.Bin) return BinState();
            return null;
        }

        // ------------------------------------------------------------------ volume mixer

        /// <summary>The volume or the device changed: redraw the mixer icons.</summary>
        public void AudioChanged()
        {
            int level = Audio == null || !Audio.HasDevice ? -1 : Tools.LevelOf(Audio.Volume);
            bool mute = Audio != null && Audio.Mute;
            if (level == Tools.IconLevel && mute == Tools.IconMute) return;
            Tools.IconLevel = level; Tools.IconMute = mute;
            ToolIconsChanged();
        }

        /// <summary>For the tooltip of the mixer icon: "45 %", "muted" or "no output device".</summary>
        public string MixerState()
        {
            EnsureAudio();
            if (!Audio.HasDevice) Audio.Poll();
            if (!Audio.HasDevice) return L.T("kein Ausgabegerät", "no output device");
            return Audio.Mute ? L.T("stumm", "muted") : (int)Math.Round(Audio.Volume * 100) + " %";
        }

        public void ChangeMasterVolume(int notches)
        {
            EnsureAudio();
            Audio.Poll();
            if (!Audio.HasDevice) return;
            Audio.SetVolume((float)Math.Round(Audio.Volume * 50 + notches) / 50f);
            AudioChanged();
            if (FlyoutIs(Tools.Mixer)) Flyout.View.Reload();
        }

        public void ToggleMasterMute()
        {
            EnsureAudio();
            Audio.Poll();
            if (!Audio.HasDevice) return;
            Audio.SetMute(!Audio.Mute);
            AudioChanged();
            if (FlyoutIs(Tools.Mixer)) Flyout.View.Reload();
        }

        // ------------------------------------------------------------------ microphone

        public void ToggleMic()
        {
            EnsureMics();
            Mics.Poll();
            if (!Mics.HasDevice) { Notify(L.T("Es ist kein Mikrofon angeschlossen.", "No microphone is connected."), ToolTipIcon.Info); MicChanged(); return; }
            Mics.SetMuted(!Mics.Muted);
            MicChanged();
        }

        void ChangeMicVolume(int notches)
        {
            EnsureMics();
            Mics.Poll();
            if (Mics.Volume < 0) return;
            Mics.SetVolume((float)Math.Round(Mics.Volume * 50 + notches) / 50f);
        }

        void MicChanged()
        {
            int s = Mics == null ? 0 : !Mics.HasDevice ? -1 : Mics.Muted ? 1 : 0;
            if (s == Tools.MicState) return;
            Tools.MicState = s;
            ToolIconsChanged();
        }

        // ------------------------------------------------------------------ night light

        public void ToggleNightLight()
        {
            bool? on = NightLight.Read();
            if (on == null || !NightLight.Set(!on.Value)) { NightLight.OpenSettings(this); return; }
            NightChanged(!on.Value);
        }

        void NightChanged(bool? on)
        {
            int s = on == null ? -1 : on.Value ? 1 : 0;
            if (s == Tools.NightState) return;
            Tools.NightState = s;
            ToolIconsChanged();
        }

        // ------------------------------------------------------------------ screen brightness

        /// <summary>"75 %" per screen that can be set, from the last reading; reads again in the background when old.</summary>
        string BrightnessState()
        {
            EnsureDisplays();
            var list = Displays.Monitors;
            if (list == null || (DateTime.UtcNow - lastBrightnessRead).TotalSeconds > 30)
            {
                lastBrightnessRead = DateTime.UtcNow;
                Displays.Refresh(RefreshBarHint);
            }
            if (list == null) return null;
            var parts = new List<string>();
            foreach (var m in list) if (m.Brightness >= 0) parts.Add(m.Brightness + " %");
            return parts.Count == 0 ? L.T("nicht einstellbar", "cannot be set") : string.Join("  ·  ", parts);
        }
        DateTime lastBrightnessRead;

        // ------------------------------------------------------------------ monitor input

        /// <summary>The screens with their inputs as last read (UI thread); null until the first reading.</summary>
        public List<InputScreen> InputScreens;
        DateTime lastInputRead;
        readonly System.Windows.Forms.Timer inputSettle = new System.Windows.Forms.Timer { Interval = 2500 };
        bool inputSettleHooked;

        /// <summary>The settings of a screen's inputs; created when asked to.</summary>
        public MonitorInputSettings InputSettings(string key, bool create)
        {
            if (Settings.MonitorInputs == null) { if (!create) return null; Settings.MonitorInputs = new List<MonitorInputSettings>(); }
            var e = Settings.MonitorInputs.Find(x => x != null && string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase));
            if (e == null && create) { e = new MonitorInputSettings { Key = key }; Settings.MonitorInputs.Add(e); }
            if (e != null && e.Inputs == null) e.Inputs = new List<InputSetting>();
            return e;
        }

        /// <summary>Reads the screens and their inputs in the background; done runs on the UI thread afterwards.</summary>
        public void RefreshInputs(Action done)
        {
            EnsureDisplays();
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Settings.MonitorInputs != null) foreach (var e in Settings.MonitorInputs) if (e != null && e.CapsRead && e.Key != null) known.Add(e.Key);
            List<InputScreen> list = null;
            Displays.Job(() => list = Displays.ReadInputsNow(known), () =>
            {
                if (list != null)
                {
                    bool changed = false;
                    foreach (var s in list)
                    {
                        if (!s.Ddc) continue;
                        var e = InputSettings(s.Key, true);
                        if (s.CapsRead) { e.CapsRead = true; e.Caps = s.Caps; changed = true; }
                        changed |= InputNames.Ensure(e, s);
                    }
                    if (changed) SaveSettings();
                    InputScreens = list;
                    lastInputRead = DateTime.UtcNow;
                }
                if (done != null) done();
            });
        }

        /// <summary>Switches a screen to an input. The popup ticks it at once; a reading follows once the monitor has settled.</summary>
        public void SwitchInput(InputScreen s, int value)
        {
            EnsureDisplays();
            int before = s.Current;
            s.Current = value;
            string device = s.Device, name = s.Name;
            bool ok = false;
            Displays.Job(() => ok = Displays.SetInputNow(device, value), () =>
            {
                if (!ok)
                {
                    s.Current = before;
                    Notify(L.T(L.Q(name) + " lässt sich nicht umschalten.", L.Q(name) + " cannot be switched."), ToolTipIcon.Warning);
                }
                if (!inputSettleHooked)
                {
                    inputSettleHooked = true;
                    inputSettle.Tick += delegate { inputSettle.Stop(); RefreshInputs(AfterInputRead); };
                }
                inputSettle.Stop();
                inputSettle.Start();
                AfterInputRead();
            });
        }

        void AfterInputRead()
        {
            RefreshBarHint();
            if (FlyoutIs(Tools.Input)) Flyout.View.Reload();
        }

        /// <summary>For the tooltip: the input of each screen shown in the popup, from the last reading.</summary>
        string InputState()
        {
            if (InputScreens == null || (DateTime.UtcNow - lastInputRead).TotalSeconds > 30)
            {
                lastInputRead = DateTime.UtcNow;
                RefreshInputs(RefreshBarHint);
            }
            if (InputScreens == null) return null;
            var parts = new List<string>();
            foreach (var s in InputScreens)
            {
                var e = InputSettings(s.Key, false);
                if (!s.Ddc || s.Current <= 0 || (e != null && e.Hidden)) continue;
                var inp = e == null ? null : e.Inputs.Find(i => i.Value == s.Current);
                parts.Add(inp != null ? InputNames.Of(inp) : InputNames.Std(s.Current));
            }
            return parts.Count == 0 ? null : string.Join("  ·  ", parts);
        }

        // ------------------------------------------------------------------ Recycle Bin

        void BinChanged(bool? full)
        {
            bool f = full ?? false;
            if (f == Tools.BinFull) return;
            Tools.BinFull = f;
            binInfo = null;
            ToolIconsChanged();
        }

        /// <summary>"empty", or the number of items and their size. Counting looks at every drive, so it runs in the background.</summary>
        string BinState()
        {
            BinChanged(Tools.ReadBinFull());
            if (!Tools.BinFull) return L.T("leer", "empty");
            if (!binQuerying && (binInfo == null || (DateTime.UtcNow - binInfoTime).TotalSeconds > 10))
            {
                binQuerying = true;
                RunStaThread(() =>
                {
                    long items, bytes;
                    bool ok = Shell.QueryRecycleBin(out items, out bytes);
                    Post(() =>
                    {
                        binQuerying = false;
                        binInfoTime = DateTime.UtcNow;
                        binInfo = !ok ? null : items == 0 ? L.T("leer", "empty")
                            : items + (items == 1 ? L.T(" Element", " item") : L.T(" Elemente", " items")) + "  ·  " + SizeText(bytes);
                        RefreshBarHint();
                    });
                });
            }
            return binInfo;
        }

        static string SizeText(long bytes)
        {
            if (bytes < 1024 * 1024) return Math.Max(1, (bytes + 1023) / 1024) + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024)).ToString("0") + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB";
        }

        public void EmptyRecycleBin()
        {
            IntPtr owner = Dock != null ? Dock.Handle : IntPtr.Zero;
            RunStaThread(() =>
            {
                Shell.EmptyRecycleBin(owner);   // Windows asks first
                Post(() => { binInfo = null; BinChanged(Tools.ReadBinFull()); });
            });
        }

        /// <summary>Files dropped onto the Recycle Bin icon: into the Recycle Bin, as in Explorer.</summary>
        public void RecycleFiles(string[] files)
        {
            if (files == null || files.Length == 0) return;
            RunStaThread(() =>
            {
                Shell.RecycleFiles(files);
                Post(() => { binInfo = null; BinChanged(Tools.ReadBinFull()); });
            });
        }

        // ------------------------------------------------------------------ menus

        void AddTool(DockItem tool, List<DockItem> list, int index)
        {
            InsertItems(list, index, new List<DockItem> { tool });
            ToolTick();
        }

        /// <summary>From the search: puts the tool at the end of the bar.</summary>
        public void AddTool(DockItem tool) { AddTool(tool, Store.Items, Store.Items.Count); }

        /// <summary>"Add" → "Windows tool" → the tools.</summary>
        ToolStripMenuItem AddToolMenu(List<DockItem> list, int insertAt)
        {
            var m = new ToolStripMenuItem(L.T("Windows-Werkzeug", "Windows tool"));
            foreach (var t in Tools.All)
            {
                var tool = t;
                m.DropDownItems.Add(MI(tool.Name, () => AddTool(tool.NewItem(), list, insertAt)));
            }
            return m;
        }

        /// <summary>The context menu of a tool on the bar.</summary>
        void AddToolItems(ContextMenuStrip m, DockItem it, DockItem container, Rectangle anchor)
        {
            var items = m.Items;
            var t = Tools.Of(it);
            Func<string, Action, ToolStripMenuItem> first = (text, a) =>
            {
                var mi = MI(text, a);
                mi.Font = new Font(m.Font, FontStyle.Bold);
                items.Add(mi);
                return mi;
            };
            if (t == Tools.Mixer)
            {
                first(L.T("Öffnen", "Open"), () => ClickTool(it, anchor));
                EnsureAudio();
                if (Audio.HasDevice)
                {
                    var mute = MI(L.T("Stumm", "Mute"), ToggleMasterMute);
                    mute.Checked = Audio.Mute;
                    items.Add(mute);
                }
                items.Add(MI(L.T("Soundeinstellungen von Windows …", "Windows sound settings …"), () => Tools.OpenSoundSettings(this)));
                items.Add(MI(L.T("Lautstärkemixer von Windows …", "Windows volume mixer …"), () => Tools.OpenClassicMixer(this)));
            }
            else if (t == Tools.Mic)
            {
                EnsureMics();
                Mics.Poll();
                var mute = first(L.T("Stumm", "Mute"), ToggleMic);
                mute.Checked = Mics.Muted;
                mute.Enabled = Mics.HasDevice;
                items.Add(MI(L.T("Aufnahmegeräte von Windows …", "Windows recording devices …"), () => Tools.OpenRecordingDevices(this)));
                items.Add(MI(L.T("Soundeinstellungen von Windows …", "Windows sound settings …"), () => Tools.OpenSoundSettings(this)));
            }
            else if (t == Tools.Brightness)
            {
                first(L.T("Öffnen", "Open"), () => ClickTool(it, anchor));
                bool? on = NightLight.Read();
                if (on != null)
                {
                    var night = MI(Tools.Night.Name, ToggleNightLight);
                    night.Checked = on.Value;
                    items.Add(night);
                }
                items.Add(MI(L.T("Anzeigeeinstellungen von Windows …", "Windows display settings …"), () => Tools.OpenDisplaySettings(this)));
            }
            else if (t == Tools.Input)
            {
                first(L.T("Öffnen", "Open"), () => ClickTool(it, anchor));
                items.Add(MI(L.T("Anzeigeeinstellungen von Windows …", "Windows display settings …"), () => Tools.OpenDisplaySettings(this)));
            }
            else if (t == Tools.Night)
            {
                bool? on = NightLight.Read();
                var night = first(Tools.Night.Name, ToggleNightLight);
                night.Checked = on ?? false;
                items.Add(MI(L.T("Einstellungen für den Nachtmodus …", "Night light settings …"), () => NightLight.OpenSettings(this)));
            }
            else if (t == Tools.Desktop)
            {
                first(Tools.Desktop.Name, () => RunTool(t, it, anchor));
            }
            else if (t == Tools.Bin)
            {
                first(L.T("Öffnen", "Open"), () => Tools.OpenRecycleBin(this));
                BinChanged(Tools.ReadBinFull());
                var empty = MI(L.T("Papierkorb leeren …", "Empty Recycle Bin …"), EmptyRecycleBin);
                empty.Enabled = Tools.BinFull;
                items.Add(empty);
            }
            if (t != null) items.Add(new ToolStripSeparator());
            items.Add(MI(L.T("Umbenennen …", "Rename …"), () => Rename(it)));
            items.Add(MoveToGroupMenu(it, container));
            items.Add(new ToolStripSeparator());
            items.Add(MI(L.T("Aus der Leiste entfernen", "Remove from the bar"), () => Remove(it)));
        }

        // ------------------------------------------------------------------ command line

        /// <summary>The named signal that "ToolRow.exe /mic" (and the others) sets in the running ToolRow.</summary>
        public static string SignalName(ToolInfo t)
        {
            return t == Tools.Mixer ? @"Local\ToolRow.Mixer" : @"Local\ToolRow.Tool." + t.Id;
        }

        /// <summary>The tool an argument such as "/mic" names, or null.</summary>
        public static ToolInfo ToolOfArg(string a)
        {
            if (a == null || a.Length < 2 || a[0] != '/') return null;
            foreach (var t in Tools.All) if (string.Equals(a.Substring(1), t.Id, StringComparison.OrdinalIgnoreCase)) return t;
            return null;
        }
    }
}
