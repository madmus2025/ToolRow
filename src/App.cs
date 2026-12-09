using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;
using Timer = System.Windows.Forms.Timer;

namespace ToolRow
{
    /// <summary>Central controller: owns the data, the bar, menus, search and all actions.</summary>
    public partial class App
    {
        public const string DragFormat = "ToolRow.Item";
        public static readonly string[] HotkeyKeys = { "Ctrl+Alt+Space", "Ctrl+Shift+Space", "Alt+Space", "Ctrl+Alt+S", "Win+Alt+Space", "" };
        public static string[] HotkeyNames
        {
            get
            {
                return L.En
                    ? new[] { "Ctrl+Alt+Space", "Ctrl+Shift+Space", "Alt+Space", "Ctrl+Alt+S", "Win+Alt+Space", "No hotkey" }
                    : new[] { "Strg+Alt+Leertaste", "Strg+Umschalt+Leertaste", "Alt+Leertaste", "Strg+Alt+S", "Win+Alt+Leertaste", "Kein Hotkey" };
            }
        }
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static App Current;
        public Store Store;
        public Theme Theme;
        public float ScaleF = 1f;
        public Font UiFont, UiFontBold, TitleFont, SmallFont, BigFont;
        public Icon AppIcon;
        public Control Ui;
        public DockForm Dock;
        public HintForm Hint;
        public GroupPopup Popup;
        public AppCatalog Catalog;
        public bool MenuOpen;
        SearchForm search;
        NotifyIcon tray;
        ContextMenuStrip trayMenu, currentMenu;
        FileSystemWatcher watcher;
        Timer saveTimer, reloadTimer, loadRetryTimer, toolTimer;
        bool savePending, cleanedUp;
        // true while items.json could not be read: the empty bar must never be saved over the real one
        bool itemsBlocked, saveAfterStart;
        int loadRetries;

        public AppSettings Settings { get { return Store.Settings; } }
        public int S(int v) { return (int)Math.Round(v * ScaleF); }
        public int IconPx { get { return S(Settings.IconSize); } }
        public bool GlassActive { get { return Settings.Glass; } }
        public string FullPath(DockItem it) { return it == null ? null : Store.Resolve(it.Path); }
        public void Post(Action a) { try { Ui.BeginInvoke(a); } catch { } }

        // ================================================================= startup

        public void Start(string[] args, EventWaitHandle searchSignal, EventWaitHandle exitSignal, EventWaitHandle[] toolSignals)
        {
            Current = this;
            NoteExeId();
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) ScaleF = g.DpiX / 96f;
            UiFont = new Font("Segoe UI", 9.5f);
            UiFontBold = new Font("Segoe UI Semibold", 9.5f);
            TitleFont = new Font("Segoe UI Semibold", 10.5f);
            SmallFont = new Font("Segoe UI", 8.5f);
            BigFont = new Font("Segoe UI", 15.75f);
            AppIcon = LoadAppIcon();

            Ui = new Control();
            IntPtr force = Ui.Handle;

            Store = new Store();
            Store.LoadSettings();
            L.Apply(Settings.Language);
            string firstRunMsg = null, branch;
            bool itemsFound = Store.ItemsExist;
            if (itemsFound)
            {
                firstRunMsg = LoadItemsAtStart();
                branch = itemsBlocked ? "unreadable, waiting" : saveAfterStart ? "damaged, backup loaded" : "loaded";
            }
            else if (!string.IsNullOrEmpty(Settings.DataDir) && !Directory.Exists(Settings.DataDir))
            {
                // a synced or network data folder that is not there yet (drive not connected, sync program not started)
                itemsBlocked = true;
                branch = "data folder missing, waiting";
                firstRunMsg = L.T("Der Datenordner ist noch nicht erreichbar: ", "The data folder is not reachable yet: ") + Settings.DataDir
                    + L.T(". ToolRow versucht es weiter.", ". ToolRow keeps trying.");
            }
            else if (Store.SettingsFromFile)
            {
                // Not the first start: there was a bar before. A missing items.json right after logon is more likely
                // "not visible yet" than gone, so wait for it instead of starting over with an empty bar.
                itemsBlocked = true;
                branch = "items.json missing, waiting";
                firstRunMsg = L.T("Die Leiste (items.json) ist gerade nicht zu finden. ToolRow wartet darauf und speichert bis dahin nichts.",
                                  "The bar (items.json) cannot be found right now. ToolRow waits for it and saves nothing until then.");
            }
            else
            {
                firstRunMsg = FirstRunImport();
                TrySaveItems();
                SaveSettings();
                branch = "first start";
            }
            LogStart(itemsFound, branch);
            RepairAutostart();

            Theme = Theme.Create(Settings.Theme);
            IconCache.Init(Ui);
            IconCache.Updated += OnIconsUpdated;
            Catalog = new AppCatalog(Ui);
            Hint = new HintForm(this);
            Dock = new DockForm(this);
            IntPtr dh = Dock.Handle;

            saveTimer = new Timer { Interval = 600 };
            saveTimer.Tick += delegate { saveTimer.Stop(); TrySaveItems(); };
            reloadTimer = new Timer { Interval = 900 };
            reloadTimer.Tick += delegate { reloadTimer.Stop(); ReloadFromDisk(); };
            if (itemsBlocked) StartLoadRetry();
            if (saveAfterStart) ScheduleSave();

            CreateTray();
            ToolTick();
            PrefetchIcons();
            Dock.ApplySettings();
            toolTimer = new Timer { Interval = 1000 };
            toolTimer.Tick += delegate { ToolTick(); };
            toolTimer.Start();
            StartUpdateTimer();
            RegisterHotkey();
            PrefetchTargets();
            if (Settings.SearchApps) Catalog.RefreshIfOld();
            StartWatcher();

            Application.ApplicationExit += delegate { Cleanup(); };
            SystemEvents.SessionEnding += delegate { Cleanup(); };

            var t = new Thread(() =>
            {
                var handles = new List<WaitHandle> { searchSignal, exitSignal };
                handles.AddRange(toolSignals);
                while (true)
                {
                    int which = WaitHandle.WaitAny(handles.ToArray());
                    if (which == 0) Post(ShowSearch);
                    else if (which >= 2) { var tool = Tools.All[which - 2]; Post(() => CommandTool(tool)); }
                    else { Post(Exit); return; }
                }
            }) { IsBackground = true };
            t.Start();

            if (firstRunMsg != null) Notify(firstRunMsg, ToolTipIcon.Info);
            foreach (var a in args)
            {
                if (a.Equals("/search", StringComparison.OrdinalIgnoreCase)) ShowSearch();
                else if (ToolOfArg(a) != null) CommandTool(ToolOfArg(a));
            }
        }

        Icon LoadAppIcon()
        {
            try
            {
                using (var s = typeof(App).Assembly.GetManifestResourceStream("ToolRow.app.ico"))
                    if (s != null) return new Icon(s, SystemInformation.SmallIconSize);
            }
            catch { }
            return SystemIcons.Application;
        }

        /// <summary>
        /// Loads the bar at program start. If items.json is busy or unreadable (seen at logon), the bar stays empty but
        /// blocked: nothing is saved over the real file, and a timer keeps trying until it can be read.
        /// </summary>
        string LoadItemsAtStart()
        {
            try { Store.LoadItems(10); return null; }
            catch (Exception ex)
            {
                Log("items.json could not be read at start: " + ex.GetType().Name + ": " + ex.Message);
                bool broken = !(ex is IOException || ex is UnauthorizedAccessException);
                if (broken)
                {
                    // the content itself is damaged, not just busy: keep it for inspection and take the version before the last save
                    try { File.Copy(Store.ItemsPath, Store.ItemsPath + ".defekt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
                    if (Store.TryLoadBackup())
                    {
                        Log("Loaded items.json.bak instead.");
                        saveAfterStart = true;
                        return L.T("items.json war beschädigt, die Version davor wurde geladen. Die beschädigte Datei wurde gesichert.",
                                   "items.json was damaged, the version before it was loaded. The damaged file was kept.");
                    }
                }
                Store.Items = new List<DockItem>();
                itemsBlocked = true;
                return L.T("Die Leiste konnte noch nicht geladen werden (", "The bar could not be loaded yet (") + ex.Message
                    + L.T("). ToolRow versucht es weiter und speichert bis dahin nichts.", "). ToolRow keeps trying and saves nothing until then.");
            }
        }

        /// <summary>Retries loading every 2 seconds while the bar is blocked.</summary>
        void StartLoadRetry()
        {
            if (loadRetryTimer == null)
            {
                loadRetryTimer = new Timer { Interval = 2000 };
                loadRetryTimer.Tick += delegate
                {
                    if (!itemsBlocked) { loadRetryTimer.Stop(); return; }
                    loadRetries++;
                    if (!Store.ItemsExist)
                    {
                        // still not there after two minutes, although the folder is: take the version before the last save,
                        // or start with an empty bar (the watcher still picks the file up should it appear later)
                        if (loadRetries >= 60 && Directory.Exists(Store.DataDir))
                        {
                            if (Store.TryLoadBackup())
                            {
                                Log("items.json still missing after 2 minutes, loaded items.json.bak instead.");
                                Unblock();
                                Changed();
                                Notify(L.T("items.json fehlte, die zuletzt gesicherte Version wurde geladen.", "items.json was missing, the last saved version was loaded."), ToolTipIcon.Warning);
                            }
                            else
                            {
                                Log("items.json still missing after 2 minutes and no backup, starting with an empty bar.");
                                Unblock();
                                Changed(false);
                            }
                        }
                        return;
                    }
                    try { Store.LoadItems(1); }
                    catch (Exception ex)
                    {
                        // still empty after half a minute: no copy takes that long, so take the version before the last save
                        if (loadRetries >= 15 && ex is EmptyItemsFileException && Store.TryLoadBackup())
                        {
                            Log("items.json stayed empty, loaded items.json.bak instead.");
                            Unblock();
                            Changed();
                            Notify(L.T("items.json war leer, die Version davor wurde geladen.", "items.json was empty, the version before it was loaded."), ToolTipIcon.Warning);
                        }
                        return;
                    }
                    Log("items.json loaded on attempt " + loadRetries + " of the retry timer.");
                    Unblock();
                    Changed(false);
                };
            }
            loadRetryTimer.Start();
        }

        /// <summary>One line per start in error.log: where ToolRow looked, what it found and how long after logon it ran.</summary>
        void LogStart(bool itemsFound, string branch)
        {
            string sinceLogon = "?";
            try
            {
                DateTime first = DateTime.MaxValue;
                foreach (var p in Process.GetProcessesByName("explorer"))
                {
                    try { if (p.StartTime < first) first = p.StartTime; } catch { }
                    p.Dispose();
                }
                if (first != DateTime.MaxValue) sinceLogon = (int)(DateTime.Now - first).TotalSeconds + " s";
            }
            catch { }
            Log("Start " + Updates.CurrentText + " | " + Application.ExecutablePath + " | data " + Store.DataDir + " | settings " + Store.SettingsState
                + " | items.json " + (itemsFound ? "found" : "NOT FOUND") + " | " + Store.Items.Count + " entries | " + branch
                + " | explorer started " + sinceLogon + " before");
        }

        bool loggedEmpty;

        void Unblock()
        {
            if (!itemsBlocked) return;
            itemsBlocked = false;
            Log("Bar loaded after waiting: " + Store.Items.Count + " entries.");
            if (loadRetryTimer != null) loadRetryTimer.Stop();
            Store.ClearUndo();
            StartWatcher();
        }

        string FirstRunImport()
        {
            List<string> order;
            string folder = ToolbarImport.DetectFolder(out order);
            if (folder == null)
                return L.T("Willkommen! Zieh Programme, Ordner oder Links einfach auf die Leiste. Rechtsklick = alle Funktionen.",
                           "Welcome! Just drag programs, folders or links onto the bar. Right-click = all functions.");
            var items = ToolbarImport.ImportFolder(Store, folder, order, true);
            if (items.Count == 0) return null;
            Store.Items.AddRange(items);
            Screen scr = Screen.PrimaryScreen;
            foreach (int size in new[] { 24, 20, 16 })
            {
                int cell = S(size) + 2 * S(4);
                if (items.Count * cell + S(8) <= scr.Bounds.Width || size == 16) { Settings.IconSize = size; break; }
            }
            return L.T(items.Count + " Verknüpfungen aus " + L.Q(folder) + " übernommen.\nRechtsklick auf die Leiste = alle Funktionen · " + HotkeyLabel(Settings.Hotkey) + " = Suche",
                       items.Count + " shortcuts taken over from " + L.Q(folder) + ".\nRight-click the bar = all functions · " + HotkeyLabel(Settings.Hotkey) + " = search");
        }

        void CreateTray()
        {
            trayMenu = NewMenu();
            trayMenu.Opening += (s, e) =>
            {
                trayMenu.Renderer = new MenuRenderer(Theme);
                trayMenu.Items.Clear();
                AddGeneralItems(trayMenu.Items, Store.Items, null, Store.Items.Count);
                e.Cancel = false;
            };
            tray = new NotifyIcon { Icon = AppIcon, Text = "ToolRow", ContextMenuStrip = trayMenu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowSearch(); };
            tray.BalloonTipClicked += delegate { var a = balloonClick; balloonClick = null; if (a != null) a(); };
            tray.BalloonTipClosed += delegate { balloonClick = null; };
        }

        Action balloonClick;

        public void Notify(string text, ToolTipIcon icon) { Notify(text, icon, null); }

        /// <summary>A message at the tray icon; onClick runs when it is clicked.</summary>
        public void Notify(string text, ToolTipIcon icon, Action onClick)
        {
            balloonClick = onClick;
            try { tray.ShowBalloonTip(6000, "ToolRow", text, icon); } catch { }
        }

        void OnIconsUpdated(object s, EventArgs e)
        {
            if (Dock != null) Dock.Panel.Invalidate();
            if (Popup != null && !Popup.IsDisposed) Popup.Panel.Invalidate();
            if (search != null && !search.IsDisposed) search.RefreshIcons();
        }

        void PrefetchIcons()
        {
            foreach (var kv in Store.AllLinks()) IconCache.Get(FullPath(kv.Key), IconPx);
        }

        void PrefetchTargets()
        {
            foreach (var kv in Store.AllLinks()) IconCache.GetTarget(FullPath(kv.Key));
        }

        public Screen TargetScreen()
        {
            foreach (var s in Screen.AllScreens) if (s.DeviceName == Settings.ScreenName) return s;
            return Screen.PrimaryScreen;
        }

        // ================================================================= persistence

        public void Changed() { Changed(true); }

        public void Changed(bool save)
        {
            if (Store.Items.Count == 0 && !itemsBlocked && !loggedEmpty)
            {
                // the bar just became empty: note who did it, to find the cause of an empty bar after logon
                loggedEmpty = true;
                Log("The bar is empty now (save=" + save + "). Called from:" + Environment.NewLine + Environment.StackTrace);
            }
            if (Popup != null && !Popup.IsDisposed)
            {
                if (!Store.Contains(Popup.Group)) ClosePopup(); else Popup.Relayout();
            }
            Dock.Reposition();
            if (search != null && !search.IsDisposed && search.Visible) search.Requery();
            PrefetchIcons();
            PrefetchTargets();
            if (save) ScheduleSave();
        }

        void ScheduleSave() { savePending = true; saveTimer.Stop(); saveTimer.Start(); }

        void TrySaveItems()
        {
            savePending = false;
            if (itemsBlocked) return;        // never write the empty stand-in over the real bar
            try { Store.SaveItems(); }
            catch (Exception ex) { Notify(L.T("Speichern fehlgeschlagen: ", "Saving failed: ") + ex.Message, ToolTipIcon.Error); }
        }

        public void SaveSettings()
        {
            try { Store.SaveSettings(); } catch { }
        }

        void StartWatcher()
        {
            if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); watcher = null; }
            if (itemsBlocked && !Directory.Exists(Store.DataDir)) return;   // not reachable yet: do not create it locally
            try
            {
                Directory.CreateDirectory(Store.DataDir);
                watcher = new FileSystemWatcher(Store.DataDir, "items.json");
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                FileSystemEventHandler h = (s, e) => Post(OnItemsFileChanged);
                watcher.Changed += h;
                watcher.Created += h;
                watcher.Renamed += (s, e) => Post(OnItemsFileChanged);
                watcher.EnableRaisingEvents = true;
            }
            catch { watcher = null; }
        }

        void OnItemsFileChanged()
        {
            if ((DateTime.UtcNow - Store.LastOwnSave).TotalSeconds < 3) return;
            reloadTimer.Stop();
            reloadTimer.Start();
        }

        void ReloadFromDisk()
        {
            if (savePending) return;
            try { Store.LoadItems(); }
            catch { return; }               // busy or empty for a moment: keep what is shown, the next change event tries again
            Unblock();
            Store.ClearUndo();
            Changed(false);
        }

        // ================================================================= launching

        public void Launch(DockItem it, bool admin) { Launch(it, admin, null); }

        public void Launch(DockItem it, bool admin, string extraArgs)
        {
            if (it == null || !it.IsLink) return;
            it.Launches++;
            it.LastLaunch = DateTime.UtcNow.Ticks;
            ScheduleSave();
            if (Tools.IsTool(it)) { RunTool(Tools.Of(it), it, Rectangle.Empty); return; }
            string path = FullPath(it);
            var psi = new ProcessStartInfo(path) { UseShellExecute = true };
            string args = JoinArgs(it.Args, extraArgs);
            if (args.Length > 0) psi.Arguments = args;
            string wd = string.IsNullOrEmpty(it.WorkDir) ? null : Environment.ExpandEnvironmentVariables(it.WorkDir);
            if (wd == null && IsExecutable(path)) wd = SafeDir(path);
            if (wd != null) psi.WorkingDirectory = wd;
            if (admin || it.Admin) psi.Verb = "runas";
            StartProcess(psi, it.Name);
        }

        public void LaunchAll(DockItem group)
        {
            if (group == null || group.Children == null) return;
            foreach (var c in group.Children) if (c.IsLink && !Tools.IsTool(c)) Launch(c, false);
        }

        static string CannotStart(string name)
        {
            return L.T(L.Q(name) + " konnte nicht gestartet werden:\n", L.Q(name) + " could not be started:\n");
        }

        public void StartProcess(ProcessStartInfo psi, string name)
        {
            Native.AllowSetForegroundWindow(-1);
            RunSta(() =>
            {
                try { using (Process.Start(psi)) { } }
                catch (Win32Exception ex)
                {
                    if (ex.NativeErrorCode != 1223) Post(() => Notify(CannotStart(name) + ex.Message, ToolTipIcon.Warning));
                }
                catch (Exception ex) { Post(() => Notify(CannotStart(name) + ex.Message, ToolTipIcon.Warning)); }
            });
        }

        static void RunSta(ThreadStart a)
        {
            var t = new Thread(a) { IsBackground = true };
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
        }

        static bool IsExecutable(string p)
        {
            try
            {
                if (string.IsNullOrEmpty(p) || Shell.IsUrl(p) || Shell.IsShellPath(p) || !Path.IsPathRooted(p)) return false;
                string ext = (Path.GetExtension(p) ?? "").ToLowerInvariant();
                return ext == ".exe" || ext == ".bat" || ext == ".cmd" || ext == ".com";
            }
            catch { return false; }
        }

        static string SafeDir(string p)
        {
            try { return Path.GetDirectoryName(p); } catch { return null; }
        }

        static string Quote(string s) { return s.Contains(" ") && !s.StartsWith("\"") ? "\"" + s + "\"" : s; }

        static string JoinArgs(params string[] parts)
        {
            var l = new List<string>();
            foreach (var p in parts) if (!string.IsNullOrEmpty(p) && p.Trim().Length > 0) l.Add(p.Trim());
            return string.Join(" ", l);
        }

        public void OpenLocation(DockItem it)
        {
            string full = FullPath(it);
            if (string.IsNullOrEmpty(full) || Shell.IsUrl(full) || Shell.IsShellPath(full)) return;
            RunSta(() =>
            {
                try
                {
                    string target = full;
                    if (full.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                    {
                        var li = Shell.ReadLink(full);
                        if (li != null && !string.IsNullOrEmpty(li.Target)) target = li.Target;
                    }
                    Native.AllowSetForegroundWindow(-1);
                    if (Directory.Exists(target)) Process.Start("explorer.exe", Quote(target));
                    else Process.Start("explorer.exe", "/select,\"" + target + "\"");
                }
                catch { }
            });
        }

        public void OpenWith(DockItem it, string[] files, string url)
        {
            if (Tools.IsTool(it)) return;
            var parts = new List<string>();
            if (files != null) foreach (var f in files) parts.Add("\"" + f + "\"");
            if (url != null) parts.Add("\"" + url + "\"");
            string extra = string.Join(" ", parts);
            string full = FullPath(it);
            TargetInfo ti = IconCache.GetTarget(full) ?? IconCache.ResolveNow(full);
            ProcessStartInfo psi;
            if (ti != null && ti.IsExe && !string.IsNullOrEmpty(ti.Target) && !string.Equals(full, ti.Target, StringComparison.OrdinalIgnoreCase))
            {
                psi = new ProcessStartInfo(ti.Target, JoinArgs(ti.Args, it.Args, extra)) { UseShellExecute = true };
                string wd = !string.IsNullOrEmpty(ti.WorkDir) ? ti.WorkDir : SafeDir(ti.Target);
                if (wd != null) psi.WorkingDirectory = wd;
            }
            else psi = new ProcessStartInfo(full, JoinArgs(it.Args, extra)) { UseShellExecute = true };
            if (it.Admin) psi.Verb = "runas";
            it.Launches++;
            it.LastLaunch = DateTime.UtcNow.Ticks;
            ScheduleSave();
            StartProcess(psi, it.Name);
        }

        public void CopyTo(DockItem it, string[] files)
        {
            if (Tools.IsTool(it)) return;
            string full = FullPath(it);
            TargetInfo ti = IconCache.GetTarget(full) ?? IconCache.ResolveNow(full);
            if (ti == null || !ti.IsFolder || string.IsNullOrEmpty(ti.Target)) return;
            string dest = ti.Target;
            RunSta(() => Shell.CopyFiles(files, dest));
        }

        // ================================================================= editing

        public void HandleDrop(DropInfo d)
        {
            DockItem dragged = d.DraggedId != null ? Store.FindById(d.DraggedId) : null;
            switch (d.Mode)
            {
                case DropMode.Insert:
                    if (dragged != null) MoveItem(dragged, d.List, d.Group, d.Index);
                    else AddExternal(d, d.List, d.Index);
                    break;
                case DropMode.Into:
                    if (d.Target == null || d.Target.Children == null) return;
                    if (dragged != null) MoveItem(dragged, d.Target.Children, d.Target, d.Target.Children.Count);
                    else AddExternal(d, d.Target.Children, d.Target.Children.Count);
                    break;
                case DropMode.MakeGroup:
                    if (dragged != null && d.Target != null) MakeGroup(d.Target, dragged);
                    break;
                case DropMode.OpenWith:
                    if (d.Target != null) OpenWith(d.Target, d.Files, d.Url);
                    break;
                case DropMode.CopyTo:
                    if (d.Target != null && d.Files != null) CopyTo(d.Target, d.Files);
                    break;
                case DropMode.Recycle:
                    RecycleFiles(d.Files);
                    break;
            }
            if (Popup != null && Popup.Spring) ClosePopup();
        }

        void AddExternal(DropInfo d, List<DockItem> list, int index)
        {
            var added = new List<DockItem>();
            if (d.Files != null)
                foreach (var f in d.Files) { var it = ToolbarImport.MakeItem(Store, f); if (it != null) added.Add(it); }
            else if (d.Url != null) added.Add(CreateUrlItem(d.Url, d.UrlTitle));
            InsertItems(list, index, added);
        }

        void InsertItems(List<DockItem> list, int index, List<DockItem> added)
        {
            if (added.Count == 0) return;
            Store.PushUndo();
            index = Math.Max(0, Math.Min(index, list.Count));
            list.InsertRange(index, added);
            Changed();
        }

        DockItem CreateUrlItem(string url, string title)
        {
            string name = title;
            if (string.IsNullOrEmpty(name))
            {
                Uri u;
                name = Uri.TryCreate(url, UriKind.Absolute, out u) && !string.IsNullOrEmpty(u.Host) ? u.Host.Replace("www.", "") : url;
            }
            return new DockItem { Name = name, Path = url };
        }

        public void AfterInternalDrag()
        {
            if (Popup != null && Popup.Spring) Post(() => { if (Popup != null && Popup.Spring) ClosePopup(); });
        }

        public void MoveItem(DockItem it, List<DockItem> toList, DockItem toGroup, int index)
        {
            List<DockItem> fromList; DockItem fromGroup;
            if (!Store.FindParent(it, out fromList, out fromGroup)) return;
            if (it.IsGroup && toGroup != null) return;
            int old = fromList.IndexOf(it);
            if (fromList == toList && (index == old || index == old + 1)) return;
            Store.PushUndo();
            fromList.RemoveAt(old);
            if (fromList == toList && old < index) index--;
            index = Math.Max(0, Math.Min(index, toList.Count));
            toList.Insert(index, it);
            if (fromGroup != null && fromGroup != toGroup && fromGroup.Children.Count == 0) Store.Items.Remove(fromGroup);
            Changed();
        }

        string AskGroupName()
        {
            string n = L.T("Neue Gruppe", "New group");
            return InputDialog.Ask(this, n, L.T("Name der Gruppe:", "Group name:"), n);
        }

        public void MakeGroup(DockItem target, DockItem dragged)
        {
            List<DockItem> tl, dl; DockItem tg, dg;
            if (!Store.FindParent(target, out tl, out tg) || tg != null) return;
            if (!Store.FindParent(dragged, out dl, out dg)) return;
            string name = AskGroupName();
            if (string.IsNullOrEmpty(name)) return;
            Store.PushUndo();
            dl.Remove(dragged);
            int idx = tl.IndexOf(target);
            tl[idx] = new DockItem { Kind = DockItem.KGroup, Name = name, Children = new List<DockItem> { target, dragged } };
            if (dg != null && dg.Children.Count == 0) Store.Items.Remove(dg);
            Changed();
        }

        public void NewGroup(int index)
        {
            string name = AskGroupName();
            if (string.IsNullOrEmpty(name)) return;
            InsertItems(Store.Items, index, new List<DockItem> { new DockItem { Kind = DockItem.KGroup, Name = name, Children = new List<DockItem>() } });
        }

        void NewGroupWith(DockItem it)
        {
            List<DockItem> list; DockItem grp;
            if (!Store.FindParent(it, out list, out grp)) return;
            string name = AskGroupName();
            if (string.IsNullOrEmpty(name)) return;
            Store.PushUndo();
            int rootIndex = grp == null ? Store.Items.IndexOf(it) : Store.Items.IndexOf(grp) + 1;
            list.Remove(it);
            if (grp == null) rootIndex = Math.Min(rootIndex, Store.Items.Count);
            var g = new DockItem { Kind = DockItem.KGroup, Name = name, Children = new List<DockItem> { it } };
            Store.Items.Insert(Math.Max(0, Math.Min(rootIndex, Store.Items.Count)), g);
            if (grp != null && grp.Children.Count == 0) Store.Items.Remove(grp);
            Changed();
        }

        public void Ungroup(DockItem g)
        {
            int idx = Store.Items.IndexOf(g);
            if (idx < 0) return;
            Store.PushUndo();
            Store.Items.RemoveAt(idx);
            if (g.Children != null) Store.Items.InsertRange(idx, g.Children);
            Changed();
        }

        public void Remove(DockItem it)
        {
            List<DockItem> list; DockItem grp;
            if (!Store.FindParent(it, out list, out grp)) return;
            Store.PushUndo();
            list.Remove(it);
            if (grp != null && grp.Children.Count == 0) Store.Items.Remove(grp);
            Changed();
            Notify(L.T(L.Q(it.Name) + " entfernt. Rückgängig: Rechtsklick auf die Leiste → Rückgängig.",
                       L.Q(it.Name) + " removed. To undo: right-click the bar → Undo."), ToolTipIcon.None);
        }

        public void Rename(DockItem it)
        {
            string name = InputDialog.Ask(this, L.T("Umbenennen", "Rename"), "Name:", it.Name);
            if (string.IsNullOrEmpty(name) || name == it.Name) return;
            Store.PushUndo();
            it.Name = name;
            Changed();
        }

        public void Edit(DockItem it)
        {
            using (var f = new EditForm(this, it))
            {
                if (f.ShowDialog() != DialogResult.OK) return;
                Store.PushUndo();
                IconCache.Forget(FullPath(it));
                f.ApplyTo(it);
                IconCache.Forget(FullPath(it));
                Changed();
            }
        }

        void AddSeparator(List<DockItem> list, int index)
        {
            InsertItems(list, index, new List<DockItem> { new DockItem { Kind = DockItem.KSep, Name = L.T("Trennlinie", "Separator") } });
        }

        void AddFilesDialog(List<DockItem> list, int index)
        {
            using (var d = new OpenFileDialog
            {
                Multiselect = true, DereferenceLinks = false, Title = L.T("Programme oder Dateien hinzufügen", "Add programs or files"),
                Filter = L.T("Programme und Verknüpfungen", "Programs and shortcuts") + "|*.exe;*.lnk;*.url;*.bat;*.cmd;*.appref-ms|"
                       + L.T("Alle Dateien", "All files") + "|*.*"
            })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                var added = new List<DockItem>();
                foreach (var f in d.FileNames) { var it = ToolbarImport.MakeItem(Store, f); if (it != null) added.Add(it); }
                InsertItems(list, index, added);
            }
        }

        void AddFolderDialog(List<DockItem> list, int index)
        {
            using (var d = new FolderBrowserDialog { Description = L.T("Ordner oder Laufwerk für die Leiste wählen", "Choose a folder or drive for the bar"), ShowNewFolderButton = false })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                var it = ToolbarImport.MakeItem(Store, d.SelectedPath);
                if (it != null) InsertItems(list, index, new List<DockItem> { it });
            }
        }

        void AddUrlDialog(List<DockItem> list, int index)
        {
            string url = InputDialog.Ask(this, L.T("Webseite hinzufügen", "Add website"), L.T("Adresse (URL):", "Address (URL):"), "https://");
            if (string.IsNullOrEmpty(url) || url == "https://") return;
            if (!Shell.IsUrl(url)) url = "https://" + url;
            InsertItems(list, index, new List<DockItem> { CreateUrlItem(url, null) });
        }

        public void AddCatalogApp(AppEntry e)
        {
            DockItem it = Shell.IsShellPath(e.Path) ? new DockItem { Name = e.Name, Path = e.Path } : ToolbarImport.MakeItem(Store, e.Path);
            if (it == null) return;
            it.Name = e.Name;
            InsertItems(Store.Items, Store.Items.Count, new List<DockItem> { it });
        }

        void ImportFolderDialog()
        {
            List<string> order;
            string detected = ToolbarImport.DetectFolder(out order);
            using (var d = new FolderBrowserDialog
            {
                Description = L.T("Ordner mit Verknüpfungen importieren (z. B. eine alte Taskleisten-Symbolleiste)",
                                  "Import a folder of shortcuts (e.g. an old taskbar toolbar)"),
                ShowNewFolderButton = false
            })
            {
                if (detected != null) d.SelectedPath = detected;
                if (d.ShowDialog() != DialogResult.OK) return;
                string folderName = L.Q(Path.GetFileName(d.SelectedPath));
                var r = MessageBox.Show(
                    L.T("Als eigene Gruppe importieren?\n\nJa = als Gruppe " + folderName + "\nNein = einzeln ans Ende der Leiste",
                        "Import as a group of its own?\n\nYes = as the group " + folderName + "\nNo = one by one at the end of the bar"),
                    L.T("Ordner importieren", "Import folder"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                // null: the importer looks up the toolbar order for whichever folder was picked
                var items = ToolbarImport.ImportFolder(Store, d.SelectedPath, null, r == DialogResult.No);
                if (items.Count == 0) { Notify(L.T("Keine Verknüpfungen gefunden.", "No shortcuts found."), ToolTipIcon.Info); return; }
                if (r == DialogResult.Yes)
                {
                    var kids = new List<DockItem>();
                    foreach (var it in items) if (!it.IsGroup) kids.Add(it);
                    items = new List<DockItem> { new DockItem { Kind = DockItem.KGroup, Name = Path.GetFileName(d.SelectedPath), Children = kids } };
                }
                InsertItems(Store.Items, Store.Items.Count, items);
            }
        }

        public void Undo()
        {
            if (!Store.CanUndo) return;
            ClosePopup();
            Store.Undo();
            Changed();
        }

        // ================================================================= backup / data folder

        void ExportBackup()
        {
            using (var d = new SaveFileDialog
            {
                Filter = L.T("ZIP-Archiv", "ZIP archive") + "|*.zip",
                FileName = L.T("ToolRow-Sicherung-", "ToolRow-Backup-") + DateTime.Now.ToString("yyyy-MM-dd") + ".zip"
            })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                try
                {
                    TrySaveItems();
                    if (File.Exists(d.FileName)) File.Delete(d.FileName);
                    using (var zip = ZipFile.Open(d.FileName, ZipArchiveMode.Create))
                    {
                        zip.CreateEntryFromFile(Store.ItemsPath, "items.json");
                        if (Directory.Exists(Store.LinksDir))
                            foreach (var f in Directory.GetFiles(Store.LinksDir)) zip.CreateEntryFromFile(f, "Links/" + Path.GetFileName(f));
                    }
                    Notify(L.T("Sicherung gespeichert:\n", "Backup saved:\n") + d.FileName, ToolTipIcon.Info);
                }
                catch (Exception ex) { MessageBox.Show(L.T("Sicherung fehlgeschlagen:\n", "Backup failed:\n") + ex.Message, "ToolRow", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        void ImportBackup()
        {
            using (var d = new OpenFileDialog { Filter = L.T("ToolRow-Sicherung", "ToolRow backup") + "|*.zip" })
            {
                if (d.ShowDialog() != DialogResult.OK) return;
                if (MessageBox.Show(
                        L.T("Die aktuelle Leiste wird durch die Sicherung ersetzt.\n(Rückgängig ist danach über das Menü möglich.)",
                            "The current bar will be replaced by the backup.\n(You can undo this from the menu afterwards.)"),
                        L.T("Sicherung importieren", "Import backup"),
                        MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
                string tmp = Path.Combine(Path.GetTempPath(), "ToolRow-Import-" + Guid.NewGuid().ToString("N"));
                try
                {
                    ZipFile.ExtractToDirectory(d.FileName, tmp);
                    string items = Path.Combine(tmp, "items.json");
                    if (!File.Exists(items)) throw new Exception(L.T("Keine items.json im Archiv.", "No items.json in the archive."));
                    var js = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                    var file = js.Deserialize<ItemsFile>(File.ReadAllText(items));
                    if (file == null || file.Items == null) throw new Exception(L.T("items.json ist leer oder ungültig.", "items.json is empty or invalid."));
                    string links = Path.Combine(tmp, "Links");
                    Directory.CreateDirectory(Store.LinksDir);
                    if (Directory.Exists(links))
                        foreach (var f in Directory.GetFiles(links)) File.Copy(f, Path.Combine(Store.LinksDir, Path.GetFileName(f)), true);
                    Store.PushUndo();
                    File.Copy(items, Store.ItemsPath, true);
                    Store.LoadItems();
                    Unblock();
                    Changed();
                    Notify(L.T("Sicherung importiert.", "Backup imported."), ToolTipIcon.Info);
                }
                catch (Exception ex) { MessageBox.Show(L.T("Import fehlgeschlagen:\n", "Import failed:\n") + ex.Message, "ToolRow", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                finally { try { Directory.Delete(tmp, true); } catch { } }
            }
        }

        void ChangeDataDir(string newDir)
        {
            try
            {
                newDir = Path.GetFullPath(newDir);
                if (string.Equals(newDir.TrimEnd('\\'), Store.DataDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
                bool useExisting = false;
                if (File.Exists(Path.Combine(newDir, "items.json")))
                {
                    var r = MessageBox.Show(
                        L.T("In diesem Ordner liegt bereits eine ToolRow-Leiste.\n\nJa = diese Leiste verwenden\nNein = meine aktuelle Leiste dorthin kopieren (überschreibt)",
                            "This folder already contains a ToolRow bar.\n\nYes = use that bar\nNo = copy my current bar there (overwrites)"),
                        L.T("Datenordner", "Data folder"), MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                    if (r == DialogResult.Cancel) return;
                    useExisting = r == DialogResult.Yes;
                }
                string oldLinks = Store.LinksDir;
                Directory.CreateDirectory(Path.Combine(newDir, "Links"));
                if (!useExisting && Directory.Exists(oldLinks))
                    foreach (var f in Directory.GetFiles(oldLinks)) File.Copy(f, Path.Combine(newDir, "Links", Path.GetFileName(f)), true);
                Settings.DataDir = string.Equals(newDir, Store.LocalDir, StringComparison.OrdinalIgnoreCase) ? null : newDir;
                if (useExisting) Store.LoadItems(); else Store.SaveItems();
                itemsBlocked = false;
                if (loadRetryTimer != null) loadRetryTimer.Stop();
                Store.ClearUndo();
                SaveSettings();
                StartWatcher();
                Changed(false);
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.T("Datenordner konnte nicht geändert werden:\n", "The data folder could not be changed:\n") + ex.Message,
                    "ToolRow", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ================================================================= settings / hotkey / autostart

        public static bool AutostartEnabled
        {
            get
            {
                try { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("ToolRow") != null; }
                catch { return false; }
            }
        }

        static void SetAutostart(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("ToolRow", "\"" + ExePath + "\"");
                    else k.DeleteValue("ToolRow", false);
                }
            }
            catch { }
        }

        static long exeFileId;      // NTFS file ID of ToolRow.exe, noted at start
        static string exeVolume;    // the drive it is on, e.g. X:\

        static void NoteExeId()
        {
            string exe = Application.ExecutablePath, root = Path.GetPathRoot(exe);
            if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\")) return;   // network share: file IDs are not reliable there
            exeFileId = Native.FileId(exe);
            exeVolume = root;
        }

        /// <summary>
        /// Where ToolRow.exe is now. If its folder is renamed or moved while ToolRow runs, Windows keeps reporting the path
        /// it was started from, so look the file up by its ID instead.
        /// </summary>
        public static string ExePath
        {
            get
            {
                string exe = Application.ExecutablePath;
                if (exeFileId == 0 || File.Exists(exe)) return exe;
                return Native.PathOfFileId(exeVolume, exeFileId) ?? exe;
            }
        }

        /// <summary>The exe that "Start with Windows" launches, null if autostart is off.</summary>
        static string AutostartTarget
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        string v = k == null ? null : k.GetValue("ToolRow") as string;
                        if (string.IsNullOrEmpty(v)) return null;
                        v = v.Trim();
                        if (!v.StartsWith("\"")) return v;
                        int end = v.IndexOf('"', 1);
                        return end > 0 ? v.Substring(1, end - 1) : v.Trim('"');
                    }
                }
                catch { return null; }
            }
        }

        /// <summary>
        /// If autostart points to a ToolRow.exe on a local drive that is no longer there (its folder was renamed or moved),
        /// point it here. A copy elsewhere that still exists is left alone, so trying out a second copy does not take over
        /// the autostart. Runs at start, after the settings and when Windows shuts down.
        /// </summary>
        void RepairAutostart()
        {
            try
            {
                string target = AutostartTarget, exe = ExePath;
                if (string.IsNullOrEmpty(target) || string.Equals(target, exe, StringComparison.OrdinalIgnoreCase)) return;
                string root = Path.GetPathRoot(target);
                // only local disks: a network or USB drive that is just not connected does not mean the exe moved
                if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\") || new DriveInfo(root).DriveType != DriveType.Fixed) return;
                if (File.Exists(target) || !File.Exists(exe)) return;
                SetAutostart(true);
                Log("Autostart pointed to " + target + ", which is no longer there. Now: " + exe);
            }
            catch { }
        }

        public void ShowSettings()
        {
            using (var f = new SettingsForm(this))
            {
                if (f.ShowDialog() != DialogResult.OK) return;
                bool autostart;
                f.ApplyTo(Settings, out autostart);
                L.Apply(Settings.Language);
                if (search != null && !search.IsDisposed) { search.Dispose(); search = null; }
                if (autostart != AutostartEnabled) SetAutostart(autostart);
                RepairAutostart();
                if (!string.IsNullOrEmpty(f.NewDataDir)) ChangeDataDir(f.NewDataDir);
                Theme = Theme.Create(Settings.Theme);
                SaveSettings();
                RegisterHotkey();
                ClosePopup();
                CloseFlyout();
                Dock.ApplySettings();
                PrefetchIcons();
                if (Settings.SearchApps) Catalog.RefreshIfOld();
                CheckForUpdates(false);     // just switched on: no need to wait for the timer (still at most once a day)
            }
        }

        public static string HotkeyLabel(string key)
        {
            int i = Array.IndexOf(HotkeyKeys, key ?? "");
            return i >= 0 ? HotkeyNames[i] : (key ?? "");
        }

        void RegisterHotkey()
        {
            Native.UnregisterHotKey(Dock.Handle, 1);
            string hk = Settings.Hotkey;
            if (string.IsNullOrEmpty(hk)) return;
            int mods = 0, vk = 0;
            foreach (var part in hk.Split('+'))
            {
                switch (part)
                {
                    case "Ctrl": mods |= Native.MOD_CONTROL; break;
                    case "Alt": mods |= Native.MOD_ALT; break;
                    case "Shift": mods |= Native.MOD_SHIFT; break;
                    case "Win": mods |= Native.MOD_WIN; break;
                    case "Space": vk = 0x20; break;
                    default: if (part.Length == 1) vk = char.ToUpperInvariant(part[0]); break;
                }
            }
            if (vk == 0) return;
            if (!Native.RegisterHotKey(Dock.Handle, 1, mods | Native.MOD_NOREPEAT, vk))
                Notify(L.T("Der Such-Hotkey " + HotkeyLabel(hk) + " wird schon von einem anderen Programm benutzt. Bitte in den Einstellungen einen anderen wählen.",
                           "The search hotkey " + HotkeyLabel(hk) + " is already used by another program. Please choose a different one in the settings."), ToolTipIcon.Warning);
        }

        // ================================================================= popups / search / menus

        public void ToggleGroupPopup(DockItem group, Rectangle anchor)
        {
            if (Popup != null && !Popup.IsDisposed && Popup.Group == group) { ClosePopup(); return; }
            OpenGroupPopup(group, anchor, false);
        }

        public void OpenGroupPopup(DockItem group, Rectangle anchor, bool spring)
        {
            if (Popup != null && !Popup.IsDisposed && Popup.Group == group) return;
            ClosePopup();
            Hint.HideHint();
            Popup = new GroupPopup(this, group, anchor, spring);
            Popup.Show();
        }

        public void ClosePopup()
        {
            var p = Popup;
            Popup = null;
            if (p != null && !p.IsDisposed) p.Close();
        }

        public void ClosePopupSoon() { Post(ClosePopup); }

        public void ShowSearch()
        {
            ClosePopup();
            Hint.HideHint();
            if (search == null || search.IsDisposed) search = new SearchForm(this);
            search.ShowSearch();
        }

        void ToggleVisible()
        {
            Settings.Visible = !Settings.Visible;
            SaveSettings();
            ClosePopup();
            CloseFlyout();
            Dock.ApplySettings();
        }

        public ContextMenuStrip NewMenu()
        {
            var m = new ContextMenuStrip { Renderer = new MenuRenderer(Theme), ShowImageMargin = false, ShowCheckMargin = true, Font = new Font("Segoe UI", 9.5f) };
            m.Opening += delegate { MenuOpen = true; };
            m.Closed += delegate { MenuOpen = false; };
            return m;
        }

        public static ToolStripMenuItem MI(string text, Action a)
        {
            var m = new ToolStripMenuItem(text);
            if (a != null) m.Click += delegate { a(); };
            return m;
        }

        public void ShowContextMenu(Control src, DockItem it, DockItem container, Point screenPt, Rectangle anchor)
        {
            Hint.HideHint();
            if (currentMenu != null) { currentMenu.Dispose(); currentMenu = null; }
            var m = NewMenu();
            currentMenu = m;
            var items = m.Items;
            List<DockItem> list = container != null ? container.Children : Store.Items;
            int insertAt = it != null ? list.IndexOf(it) + 1 : list.Count;

            if (Tools.IsTool(it)) AddToolItems(m, it, container, anchor);
            else if (it != null && it.IsLink)
            {
                var open = MI(L.T("Öffnen", "Open"), () => Launch(it, false));
                open.Font = new Font(m.Font, FontStyle.Bold);
                items.Add(open);
                items.Add(MI(L.T("Als Administrator ausführen", "Run as administrator"), () => Launch(it, true)));
                string full = FullPath(it);
                bool isFile = !Shell.IsUrl(full) && !Shell.IsShellPath(full);
                if (isFile) items.Add(MI(L.T("Dateispeicherort öffnen", "Open file location"), () => OpenLocation(it)));
                items.Add(new ToolStripSeparator());
                items.Add(MI(L.T("Umbenennen …", "Rename …"), () => Rename(it)));
                items.Add(MI(L.T("Bearbeiten …", "Edit …"), () => Edit(it)));
                if (isFile) items.Add(MI(L.T("Windows-Eigenschaften …", "Windows properties …"), () => Shell.ShowProperties(full)));
                items.Add(MoveToGroupMenu(it, container));
                items.Add(new ToolStripSeparator());
                items.Add(MI(L.T("Aus der Leiste entfernen", "Remove from the bar"), () => Remove(it)));
            }
            else if (it != null && it.IsGroup)
            {
                var open = MI(L.T("Öffnen", "Open"), () => ToggleGroupPopup(it, anchor));
                open.Font = new Font(m.Font, FontStyle.Bold);
                items.Add(open);
                items.Add(MI(L.T("Alle starten", "Launch all"), () => LaunchAll(it)));
                items.Add(new ToolStripSeparator());
                items.Add(MI(L.T("Umbenennen …", "Rename …"), () => Rename(it)));
                items.Add(MI(L.T("Gruppe auflösen", "Ungroup"), () => Ungroup(it)));
                items.Add(MI(L.T("Gruppe mit Inhalt entfernen", "Remove group and its content"), () => Remove(it)));
            }
            else if (it != null && it.IsSep)
            {
                items.Add(MI(L.T("Trennlinie entfernen", "Remove separator"), () => Remove(it)));
            }
            if (it != null) items.Add(new ToolStripSeparator());
            AddGeneralItems(items, list, container, insertAt);

            Form f = src.FindForm();
            if (f != null) Native.SetForegroundWindow(f.Handle);
            m.Show(screenPt);
        }

        ToolStripMenuItem MoveToGroupMenu(DockItem it, DockItem container)
        {
            var mv = new ToolStripMenuItem(L.T("In Gruppe verschieben", "Move to group"));
            foreach (var g in Store.Items)
                if (g.IsGroup && g != container) mv.DropDownItems.Add(MI(g.Name, () => MoveItem(it, g.Children, g, g.Children.Count)));
            if (mv.DropDownItems.Count > 0) mv.DropDownItems.Add(new ToolStripSeparator());
            mv.DropDownItems.Add(MI(L.T("Neue Gruppe …", "New group …"), () => NewGroupWith(it)));
            if (container != null)
                mv.DropDownItems.Add(MI(L.T("Aus der Gruppe herausnehmen", "Take out of the group"), () => MoveItem(it, Store.Items, null, Store.Items.IndexOf(container) + 1)));
            return mv;
        }

        void AddGeneralItems(ToolStripItemCollection items, List<DockItem> list, DockItem container, int insertAt)
        {
            var add = new ToolStripMenuItem(L.T("Hinzufügen", "Add"));
            add.DropDownItems.Add(MI(L.T("Programm oder Datei …", "Program or file …"), () => AddFilesDialog(list, insertAt)));
            add.DropDownItems.Add(MI(L.T("Ordner oder Laufwerk …", "Folder or drive …"), () => AddFolderDialog(list, insertAt)));
            add.DropDownItems.Add(MI(L.T("Webseite (URL) …", "Website (URL) …"), () => AddUrlDialog(list, insertAt)));
            add.DropDownItems.Add(MI(L.T("Installierte App (über die Suche) …", "Installed app (via search) …"), ShowSearch));
            add.DropDownItems.Add(AddToolMenu(list, insertAt));
            add.DropDownItems.Add(new ToolStripSeparator());
            add.DropDownItems.Add(MI(L.T("Trennlinie", "Separator"), () => AddSeparator(list, insertAt)));
            if (container == null) add.DropDownItems.Add(MI(L.T("Neue Gruppe …", "New group …"), () => NewGroup(insertAt)));
            items.Add(add);
            var s = MI(L.T("Suchen …", "Search …"), ShowSearch);
            s.ShortcutKeyDisplayString = HotkeyLabel(Settings.Hotkey);
            items.Add(s);
            if (Store.CanUndo) items.Add(MI(L.T("Rückgängig", "Undo"), Undo));
            var lk = MI(L.T("Leiste sperren", "Lock the bar"), () => { Settings.Locked = !Settings.Locked; SaveSettings(); });
            lk.Checked = Settings.Locked;
            items.Add(lk);
            items.Add(new ToolStripSeparator());
            items.Add(MI(L.T("Einstellungen …", "Settings …"), ShowSettings));
            var more = new ToolStripMenuItem(L.T("Weitere", "More"));
            more.DropDownItems.Add(MI(L.T("Ordner importieren …", "Import folder …"), ImportFolderDialog));
            more.DropDownItems.Add(MI(L.T("Sicherung exportieren …", "Export backup …"), ExportBackup));
            more.DropDownItems.Add(MI(L.T("Sicherung importieren …", "Import backup …"), ImportBackup));
            more.DropDownItems.Add(MI(L.T("Datenordner öffnen", "Open data folder"),
                () => StartProcess(new ProcessStartInfo(Store.DataDir) { UseShellExecute = true }, L.T("Datenordner", "Data folder"))));
            items.Add(more);
            items.Add(MI(Settings.Visible ? L.T("Leiste ausblenden", "Hide the bar") : L.T("Leiste einblenden", "Show the bar"), ToggleVisible));
            items.Add(MI(L.T("ToolRow beenden", "Exit ToolRow"), Exit));
        }

        // ================================================================= shutdown

        public void Exit()
        {
            Cleanup();
            Application.Exit();
        }

        public void Cleanup()
        {
            if (cleanedUp) return;
            cleanedUp = true;
            try { if (savePending) TrySaveItems(); } catch { }
            RepairAutostart();   // the folder may have been renamed while ToolRow ran: the next logon must still find it
            try { if (Dock != null && !Dock.IsDisposed) { Native.UnregisterHotKey(Dock.Handle, 1); Dock.RemoveAppBar(); } } catch { }
            try { if (tray != null) { tray.Visible = false; tray.Dispose(); } } catch { }
        }

        /// <summary>Appends a line to error.log in the local data folder (also used for notes that help find startup problems).</summary>
        public static void Log(string text)
        {
            try
            {
                var app = Current;
                string dir = app != null && app.Store != null ? app.Store.LocalDir : Path.GetTempPath();
                string file = Path.Combine(dir, "error.log");
                var fi = new FileInfo(file);
                if (fi.Exists && fi.Length > 256 * 1024)
                {
                    // keep the newest half: one line per start must not grow forever
                    string all = File.ReadAllText(file);
                    File.WriteAllText(file, all.Substring(all.Length / 2));
                }
                File.AppendAllText(file, DateTime.Now + "  " + text + Environment.NewLine);
            }
            catch { }
        }

        public static void ReportCrash(Exception ex)
        {
            try
            {
                var app = Current;
                string dir = app != null && app.Store != null ? app.Store.LocalDir : Path.GetTempPath();
                File.AppendAllText(Path.Combine(dir, "error.log"), DateTime.Now + "  " + ex + Environment.NewLine + Environment.NewLine);
                if (app != null) app.Notify(L.T("Ein Fehler ist aufgetreten (Details in error.log): ", "An error occurred (details in error.log): ") + ex.Message, ToolTipIcon.Warning);
            }
            catch { }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool created;
            var mutex = new Mutex(true, @"Local\ToolRow.SingleInstance", out created);
            bool exit = Array.Exists(args, a => a.Equals("/exit", StringComparison.OrdinalIgnoreCase));
            ToolInfo tool = null;
            foreach (var a in args) if (App.ToolOfArg(a) != null) tool = App.ToolOfArg(a);
            if (!created)
            {
                // already running: "/exit" ends it, "/mixer", "/mic" … run that tool, anything else opens its search.
                // Hand our foreground right to it, so the search window really gets the keyboard focus.
                Native.AllowSetForegroundWindow(-1);
                string name = exit ? @"Local\ToolRow.Exit" : tool != null ? App.SignalName(tool) : @"Local\ToolRow.ShowSearch";
                try { using (var ev = EventWaitHandle.OpenExisting(name)) ev.Set(); } catch { }
                return;
            }
            if (exit) return;
            var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ToolRow.ShowSearch");
            var exitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ToolRow.Exit");
            var toolSignals = new EventWaitHandle[Tools.All.Length];
            for (int i = 0; i < toolSignals.Length; i++) toolSignals[i] = new EventWaitHandle(false, EventResetMode.AutoReset, App.SignalName(Tools.All[i]));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => App.ReportCrash(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                var ex = e.ExceptionObject as Exception;
                if (ex != null) App.ReportCrash(ex);
                if (App.Current != null) App.Current.Cleanup();
            };
            var app = new App();
            app.Start(args, signal, exitSignal, toolSignals);
            Application.Run();
            GC.KeepAlive(mutex);
        }
    }
}
