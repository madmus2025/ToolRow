using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ToolRow
{
    public class DockItem
    {
        public const string KLink = "link", KSep = "sep", KGroup = "group";

        public DockItem() { Id = Guid.NewGuid().ToString("N"); Kind = KLink; }

        public string Id { get; set; }
        public string Kind { get; set; }
        public string Name { get; set; }
        /// <summary>File, folder, .lnk, URL or shell:AppsFolder\... ; "Links\x.lnk" is relative to the data folder.</summary>
        public string Path { get; set; }
        public string Args { get; set; }
        public string WorkDir { get; set; }
        public bool Admin { get; set; }
        public int Launches { get; set; }
        public long LastLaunch { get; set; }
        public List<DockItem> Children { get; set; }

        [ScriptIgnore] public bool IsGroup { get { return Kind == KGroup; } }
        [ScriptIgnore] public bool IsSep { get { return Kind == KSep; } }
        [ScriptIgnore] public bool IsLink { get { return Kind == KLink; } }
    }

    public class AppSettings
    {
        public AppSettings()
        {
            Edge = "bottom"; IconSize = 16; Theme = "auto"; Glass = true; Hotkey = "Ctrl+Alt+Space";
            SearchApps = true; FloatX = int.MinValue; FloatY = int.MinValue; Visible = true; Language = "auto"; Align = "start";
            UpdateCheck = true;
        }
        public string Language { get; set; }     // auto | de | en
        public string Edge { get; set; }          // bottom | top | left | right | float
        public string Align { get; set; }         // start | center | end: icons left/top, centered, right/bottom
        public string ScreenName { get; set; }    // device name, empty = primary
        public int IconSize { get; set; }
        public string Theme { get; set; }         // auto | dark | light
        public bool Glass { get; set; }
        public string Hotkey { get; set; }
        public bool SearchApps { get; set; }
        public int FloatX { get; set; }
        public int FloatY { get; set; }
        public bool Locked { get; set; }
        public bool Visible { get; set; }
        public string DataDir { get; set; }       // empty = local folder
        public bool UpdateCheck { get; set; }     // ask GitHub once a day whether a newer version is out
        public string UpdateLastCheck { get; set; }   // UTC, round-trip format
        public string UpdateLatest { get; set; }  // tag of the latest release as GitHub named it ("v1.3.0")
        public string UpdateNotified { get; set; }    // the tag the tray message was shown for (once per version)
        public List<MonitorInputSettings> MonitorInputs { get; set; }   // names and hidden inputs of the monitor input tool
    }

    public class ItemsFile
    {
        public ItemsFile() { Version = 1; Items = new List<DockItem>(); }
        public int Version { get; set; }
        public List<DockItem> Items { get; set; }
    }

    /// <summary>items.json is there but empty: usually another program is rewriting it right now, so it counts as busy.</summary>
    public class EmptyItemsFileException : IOException
    {
        public EmptyItemsFileException() : base(L.T("Die Datei ist leer.", "The file is empty.")) { }
    }

    /// <summary>Persistence: settings.json stays local, items.json + Links\ live in the (optionally synced) data folder.</summary>
    public class Store
    {
        public string LocalDir { get; private set; }
        public AppSettings Settings;
        public List<DockItem> Items = new List<DockItem>();
        public DateTime LastOwnSave = DateTime.MinValue;
        readonly List<string> undo = new List<string>();
        readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public Store()
        {
            string exeDir = System.IO.Path.GetDirectoryName(Application.ExecutablePath);
            LocalDir = File.Exists(System.IO.Path.Combine(exeDir, "portable.txt"))
                ? System.IO.Path.Combine(exeDir, "Data")
                : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ToolRow");
            Directory.CreateDirectory(LocalDir);
        }

        public string DataDir { get { return Settings == null || string.IsNullOrEmpty(Settings.DataDir) ? LocalDir : Settings.DataDir; } }
        public string LinksDir { get { return Path.Combine(DataDir, "Links"); } }
        public string ItemsPath { get { return Path.Combine(DataDir, "items.json"); } }
        string SettingsPath { get { return Path.Combine(LocalDir, "settings.json"); } }
        public bool ItemsExist { get { return File.Exists(ItemsPath); } }

        /// <summary>How the last LoadSettings went: "file", "missing" or "error: …". For the start line in error.log.</summary>
        public string SettingsState { get; private set; }
        /// <summary>True when settings.json was there and readable, so this is not the very first start.</summary>
        public bool SettingsFromFile { get { return SettingsState == "file"; } }

        public void LoadSettings()
        {
            Settings = null;
            SettingsState = "missing";
            try
            {
                if (File.Exists(SettingsPath))
                {
                    Settings = js.Deserialize<AppSettings>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                    SettingsState = Settings != null ? "file" : "error: empty";
                }
            }
            catch (Exception ex) { SettingsState = "error: " + ex.GetType().Name + ": " + ex.Message; }
            if (Settings == null) Settings = new AppSettings();
        }

        public void SaveSettings() { WriteAtomic(SettingsPath, Pretty(js.Serialize(Settings))); }

        /// <summary>The previous items.json, kept by every save.</summary>
        public string BackupPath { get { return ItemsPath + ".bak"; } }

        public void LoadItems() { LoadItems(3); }

        /// <summary>
        /// Reads items.json. Throws instead of handing back an empty bar when the file cannot be read or is empty:
        /// at logon a virus scanner, backup or sync program may hold the file or be rewriting it for a moment.
        /// A busy, empty or half-written file is tried again (attempts × 300 ms).
        /// </summary>
        public void LoadItems(int attempts)
        {
            Items = Normalize(ReadItemsFile(ItemsPath, attempts), true);
        }

        /// <summary>Loads items.json.bak, the version before the last save. False if there is none or it is unreadable too.</summary>
        public bool TryLoadBackup()
        {
            try
            {
                if (!File.Exists(BackupPath)) return false;
                Items = Normalize(ReadItemsFile(BackupPath, 1), true);
                return true;
            }
            catch { return false; }
        }

        List<DockItem> ReadItemsFile(string path, int attempts)
        {
            for (int i = 1; ; i++)
            {
                try
                {
                    string text;
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var r = new StreamReader(fs, Encoding.UTF8))
                        text = r.ReadToEnd();
                    if (string.IsNullOrWhiteSpace(text)) throw new EmptyItemsFileException();
                    var f = js.Deserialize<ItemsFile>(text);
                    if (f == null || f.Items == null)
                        throw new InvalidDataException(L.T("Die Datei enthält keine Leiste.", "The file contains no bar."));
                    return f.Items;
                }
                catch (FileNotFoundException) { throw; }
                catch (DirectoryNotFoundException) { throw; }
                catch (Exception)
                {
                    if (i >= attempts) throw;
                    System.Threading.Thread.Sleep(300);
                }
            }
        }

        public void SaveItems()
        {
            Directory.CreateDirectory(DataDir);
            LastOwnSave = DateTime.UtcNow;
            WriteAtomic(ItemsPath, Pretty(js.Serialize(new ItemsFile { Items = Items })), BackupPath);
            LastOwnSave = DateTime.UtcNow;
        }

        static List<DockItem> Normalize(List<DockItem> list, bool root)
        {
            var result = new List<DockItem>();
            if (list == null) return result;
            foreach (var it in list)
            {
                if (it == null) continue;
                if (string.IsNullOrEmpty(it.Id)) it.Id = Guid.NewGuid().ToString("N");
                if (it.Kind != DockItem.KSep && it.Kind != DockItem.KGroup) it.Kind = DockItem.KLink;
                if (it.IsGroup)
                {
                    if (!root) { result.AddRange(Normalize(it.Children, false)); continue; }
                    it.Children = Normalize(it.Children, false);
                }
                else it.Children = null;
                result.Add(it);
            }
            return result;
        }

        /// <summary>Writes via a temp file and swaps it in. With a backup path, the replaced version is kept there.</summary>
        static void WriteAtomic(string path, string text, string backup = null)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            try
            {
                if (File.Exists(path)) File.Replace(tmp, path, backup, true);
                else File.Move(tmp, path);
            }
            catch
            {
                if (backup != null) try { if (File.Exists(path)) File.Copy(path, backup, true); } catch { }
                File.Copy(tmp, path, true);
                File.Delete(tmp);
            }
        }

        static string Pretty(string json)
        {
            var sb = new StringBuilder(json.Length * 2);
            int ind = 0; bool str = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (str)
                {
                    sb.Append(c);
                    if (c == '\\' && i + 1 < json.Length) { sb.Append(json[++i]); }
                    else if (c == '"') str = false;
                    continue;
                }
                switch (c)
                {
                    case '"': str = true; sb.Append(c); break;
                    case '{':
                    case '[':
                        sb.Append(c);
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']')) { sb.Append(json[++i]); break; }
                        ind++; sb.Append('\n').Append(' ', ind * 2); break;
                    case '}':
                    case ']':
                        ind--; sb.Append('\n').Append(' ', ind * 2).Append(c); break;
                    case ',': sb.Append(",\n").Append(' ', ind * 2); break;
                    case ':': sb.Append(": "); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        // ---------- undo ----------
        public void PushUndo()
        {
            undo.Add(js.Serialize(Items));
            if (undo.Count > 40) undo.RemoveAt(0);
        }
        public bool CanUndo { get { return undo.Count > 0; } }
        public void Undo()
        {
            if (undo.Count == 0) return;
            string s = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            Items = Normalize(js.Deserialize<List<DockItem>>(s), true);
        }
        public void ClearUndo() { undo.Clear(); }

        // ---------- paths ----------
        public string Resolve(string p)
        {
            if (string.IsNullOrEmpty(p)) return p;
            if (p.StartsWith("Links\\", StringComparison.OrdinalIgnoreCase)) return Path.Combine(DataDir, p);
            if (Shell.IsUrl(p) || Shell.IsShellPath(p)) return p;
            return Environment.ExpandEnvironmentVariables(p);
        }

        /// <summary>Copies a .lnk/.url into the data folder so the dock keeps working when the original is deleted.</summary>
        public string CopyLinkIn(string src)
        {
            Directory.CreateDirectory(LinksDir);
            string name = Path.GetFileName(src);
            string dest = Path.Combine(LinksDir, name);
            int n = 2;
            while (File.Exists(dest))
                dest = Path.Combine(LinksDir, Path.GetFileNameWithoutExtension(name) + " (" + (n++) + ")" + Path.GetExtension(name));
            File.Copy(src, dest);
            return "Links\\" + Path.GetFileName(dest);
        }

        // ---------- tree helpers ----------
        public bool FindParent(DockItem it, out List<DockItem> list, out DockItem group)
        {
            group = null; list = null;
            if (it == null) return false;
            if (Items.Contains(it)) { list = Items; return true; }
            foreach (var g in Items)
                if (g.IsGroup && g.Children != null && g.Children.Contains(it)) { list = g.Children; group = g; return true; }
            return false;
        }

        public bool Contains(DockItem it) { List<DockItem> l; DockItem g; return FindParent(it, out l, out g); }

        public DockItem FindById(string id)
        {
            if (id == null) return null;
            foreach (var it in Items)
            {
                if (it.Id == id) return it;
                if (it.IsGroup && it.Children != null) foreach (var c in it.Children) if (c.Id == id) return c;
            }
            return null;
        }

        /// <summary>All launchable items with their group (null = directly in the bar).</summary>
        public List<KeyValuePair<DockItem, DockItem>> AllLinks()
        {
            var r = new List<KeyValuePair<DockItem, DockItem>>();
            foreach (var it in Items)
            {
                if (it.IsLink) r.Add(new KeyValuePair<DockItem, DockItem>(it, null));
                else if (it.IsGroup && it.Children != null)
                    foreach (var c in it.Children) if (c.IsLink) r.Add(new KeyValuePair<DockItem, DockItem>(c, it));
            }
            return r;
        }
    }

    /// <summary>Finds the folder behind a Windows 10 taskbar toolbar and imports it.</summary>
    public static class ToolbarImport
    {
        static readonly Regex RxSuffix = new Regex(@"\s*[-–]\s*(Verknüpfung|Verknuepfung|Shortcut|Kopie|Copy)(\s*\(\d+\))?\s*$", RegexOptions.IgnoreCase);
        static readonly Regex RxExt = new Regex(@"\.(exe|lnk|url|bat|cmd|com|appref-ms)$", RegexOptions.IgnoreCase);
        static readonly Regex RxNum = new Regex(@"\s+\(\d+\)$");

        public static string CleanName(string n)
        {
            if (string.IsNullOrEmpty(n)) return n;
            string s = n.Trim();
            s = RxSuffix.Replace(s, "");
            s = RxExt.Replace(s, "");
            s = RxNum.Replace(s, "");
            s = s.Trim();
            return s.Length == 0 ? n.Trim() : s;
        }

        public static string ReadToolbarBlob()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Streams\Desktop"))
                {
                    var b = k == null ? null : k.GetValue("TaskbarWinXP") as byte[];
                    if (b != null && b.Length > 2)
                        return Encoding.Unicode.GetString(b) + "\n" + Encoding.Unicode.GetString(b, 1, b.Length - 1);
                }
            }
            catch { }
            return "";
        }

        /// <summary>
        /// Finds the folder behind the old taskbar toolbar. order receives the button names in the order
        /// the toolbar shows them, or null if only the registry hint was found (it names the files, but
        /// not reliably in the order of the toolbar).
        /// </summary>
        public static string DetectFolder(out List<string> order)
        {
            order = null;
            var cands = CandidateFolders();

            // 1. the toolbar that is shown right now: exact order
            string best = null; int bestScore = 0;
            foreach (var bar in TaskbarToolbars.Read())
                foreach (var d in cands)
                {
                    int score = Matches(d, bar.Names);
                    if (score < 3) continue;
                    if (Path.GetFileName(d).Equals(bar.Title, StringComparison.OrdinalIgnoreCase)) score += 1000;
                    if (score > bestScore) { bestScore = score; best = d; order = bar.Names; }
                }
            if (best != null) return best;

            // 2. fallback: the toolbar settings in the registry
            string blob = ReadToolbarBlob();
            if (blob.Length == 0) return null;
            bestScore = 0;
            foreach (var d in cands)
            {
                string[] files;
                try { files = Directory.GetFiles(d, "*.lnk"); } catch { continue; }
                int score = 0;
                foreach (var f in files) if (blob.IndexOf(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase) >= 0) score++;
                if (score > bestScore) { bestScore = score; best = d; }
            }
            return bestScore >= 3 ? best : null;
        }

        static List<string> CandidateFolders()
        {
            var cands = new List<string>();
            AddDirs(cands, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 2);
            AddDirs(cands, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), 1);
            AddDirs(cands, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), 1);
            cands.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch"));
            return cands;
        }

        /// <summary>How many entries of the folder appear among the toolbar's button names.</summary>
        static int Matches(string folder, List<string> names)
        {
            var set = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            int n = 0;
            try
            {
                foreach (var e in Directory.GetFileSystemEntries(folder))
                    if (set.Contains(Path.GetFileName(e)) || set.Contains(Path.GetFileNameWithoutExtension(e))) n++;
            }
            catch { }
            return n;
        }

        /// <summary>The button order of the taskbar toolbar that shows this folder, or null.</summary>
        public static List<string> LiveOrderFor(string folder)
        {
            List<string> best = null; int bestScore = 2;
            foreach (var bar in TaskbarToolbars.Read())
            {
                int score = Matches(folder, bar.Names);
                if (score > bestScore) { bestScore = score; best = bar.Names; }
            }
            return best;
        }

        static void AddDirs(List<string> list, string root, int depth)
        {
            if (depth <= 0 || string.IsNullOrEmpty(root)) return;
            string[] dirs;
            try { dirs = Directory.GetDirectories(root); } catch { return; }
            foreach (var d in dirs)
            {
                try { if ((File.GetAttributes(d) & (FileAttributes.ReparsePoint | FileAttributes.System)) != 0) continue; } catch { continue; }
                list.Add(d);
                AddDirs(list, d, depth - 1);
            }
        }

        /// <summary>
        /// Imports the files of a folder (and its subfolders as groups) in the order of the taskbar
        /// toolbar. order: the toolbar's button names; null = look for a toolbar showing this folder.
        /// </summary>
        public static List<DockItem> ImportFolder(Store store, string folder, List<string> order, bool subfoldersAsGroups)
        {
            var result = new List<DockItem>();
            string[] entries;
            try { entries = Directory.GetFileSystemEntries(folder); } catch { return result; }
            var list = new List<string>();
            foreach (var e in entries)
            {
                string n = Path.GetFileName(e);
                if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || n.StartsWith("~$") || n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var attr = File.GetAttributes(e);
                    if ((attr & FileAttributes.Hidden) != 0) continue;
                    if ((attr & FileAttributes.Directory) != 0 && !subfoldersAsGroups) continue;
                }
                catch { continue; }
                list.Add(e);
            }
            if (order == null) order = LiveOrderFor(folder);
            OrderEntries(list, order, order == null ? ReadToolbarBlob() : null);
            foreach (var e in list)
            {
                if (Directory.Exists(e))
                {
                    var kids = ImportFolder(store, e, new List<string>(), false);   // inside a group: alphabetical
                    if (kids.Count > 0) result.Add(new DockItem { Kind = DockItem.KGroup, Name = Path.GetFileName(e), Children = kids });
                }
                else
                {
                    var it = MakeItem(store, e);
                    if (it != null) result.Add(it);
                }
            }
            return result;
        }

        /// <summary>
        /// Sorts paths by their position in order (toolbar names: file name with or without extension,
        /// or the localized display name such as "Editor"), else by their position in the registry blob.
        /// Anything not found goes to the end, alphabetically.
        /// </summary>
        public static void OrderEntries(List<string> paths, List<string> order, string blob)
        {
            var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in paths) rank[p] = Rank(p, order, blob);
            paths.Sort((a, b) =>
            {
                int c = rank[a].CompareTo(rank[b]);
                return c != 0 ? c : string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.CurrentCultureIgnoreCase);
            });
        }

        static int Rank(string path, List<string> order, string blob)
        {
            if (order != null && order.Count > 0)
            {
                string file = Path.GetFileName(path), bare = Path.GetFileNameWithoutExtension(path);
                int i = order.FindIndex(n => n.Equals(bare, StringComparison.OrdinalIgnoreCase) || n.Equals(file, StringComparison.OrdinalIgnoreCase));
                if (i < 0)
                {
                    string disp = Shell.DisplayName(path);
                    if (!string.IsNullOrEmpty(disp)) i = order.FindIndex(n => n.Equals(disp, StringComparison.OrdinalIgnoreCase));
                }
                return i < 0 ? int.MaxValue : i;
            }
            if (!string.IsNullOrEmpty(blob))
            {
                int i = blob.IndexOf(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase);
                if (i >= 0) return i;
            }
            return int.MaxValue;
        }

        public static DockItem MakeItem(Store store, string f)
        {
            try
            {
                string ext = (Path.GetExtension(f) ?? "").ToLowerInvariant();
                string disp = Shell.DisplayName(f);
                var it = new DockItem();
                it.Path = (ext == ".lnk" || ext == ".url" || ext == ".appref-ms") ? store.CopyLinkIn(f) : f;
                string fallback = Path.GetFileNameWithoutExtension(f);
                if (string.IsNullOrEmpty(fallback)) fallback = f.TrimEnd('\\');
                it.Name = CleanName(string.IsNullOrEmpty(disp) ? fallback : disp);
                return it;
            }
            catch { return null; }
        }
    }
}
