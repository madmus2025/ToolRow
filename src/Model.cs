using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuickDock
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
            SearchApps = true; FloatX = int.MinValue; FloatY = int.MinValue; Visible = true;
        }
        public string Edge { get; set; }          // bottom | top | left | right | float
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
    }

    public class ItemsFile
    {
        public ItemsFile() { Version = 1; Items = new List<DockItem>(); }
        public int Version { get; set; }
        public List<DockItem> Items { get; set; }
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
                : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickDock");
            Directory.CreateDirectory(LocalDir);
        }

        public string DataDir { get { return Settings == null || string.IsNullOrEmpty(Settings.DataDir) ? LocalDir : Settings.DataDir; } }
        public string LinksDir { get { return Path.Combine(DataDir, "Links"); } }
        public string ItemsPath { get { return Path.Combine(DataDir, "items.json"); } }
        string SettingsPath { get { return Path.Combine(LocalDir, "settings.json"); } }
        public bool ItemsExist { get { return File.Exists(ItemsPath); } }

        public void LoadSettings()
        {
            Settings = null;
            try { if (File.Exists(SettingsPath)) Settings = js.Deserialize<AppSettings>(File.ReadAllText(SettingsPath, Encoding.UTF8)); }
            catch { }
            if (Settings == null) Settings = new AppSettings();
        }

        public void SaveSettings() { WriteAtomic(SettingsPath, Pretty(js.Serialize(Settings))); }

        public void LoadItems()
        {
            var f = js.Deserialize<ItemsFile>(File.ReadAllText(ItemsPath, Encoding.UTF8));
            Items = Normalize(f == null ? null : f.Items, true);
        }

        public void SaveItems()
        {
            Directory.CreateDirectory(DataDir);
            LastOwnSave = DateTime.UtcNow;
            WriteAtomic(ItemsPath, Pretty(js.Serialize(new ItemsFile { Items = Items })));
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

        static void WriteAtomic(string path, string text)
        {
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            try
            {
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            catch
            {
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

        public static string DetectFolder(out string blob)
        {
            blob = ReadToolbarBlob();
            if (blob.Length == 0) return null;
            var cands = new List<string>();
            AddDirs(cands, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 2);
            AddDirs(cands, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), 1);
            AddDirs(cands, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), 1);
            cands.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch"));
            string best = null; int bestScore = 0;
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

        public static List<DockItem> ImportFolder(Store store, string folder, string blob, bool subfoldersAsGroups)
        {
            var result = new List<DockItem>();
            string[] files;
            try { files = Directory.GetFiles(folder); } catch { return result; }
            var list = new List<string>();
            foreach (var f in files)
            {
                string n = Path.GetFileName(f);
                if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || n.StartsWith("~$") || n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                try { if ((File.GetAttributes(f) & FileAttributes.Hidden) != 0) continue; } catch { continue; }
                list.Add(f);
            }
            blob = blob ?? "";
            list.Sort((a, b) =>
            {
                int ia = Pos(blob, a), ib = Pos(blob, b);
                if (ia != ib) return ia.CompareTo(ib);
                return string.Compare(Path.GetFileName(a), Path.GetFileName(b), StringComparison.CurrentCultureIgnoreCase);
            });
            foreach (var f in list) { var it = MakeItem(store, f); if (it != null) result.Add(it); }
            if (subfoldersAsGroups)
            {
                string[] dirs;
                try { dirs = Directory.GetDirectories(folder); } catch { dirs = new string[0]; }
                foreach (var d in dirs)
                {
                    try { if ((File.GetAttributes(d) & FileAttributes.Hidden) != 0) continue; } catch { continue; }
                    var kids = ImportFolder(store, d, blob, false);
                    if (kids.Count > 0) result.Add(new DockItem { Kind = DockItem.KGroup, Name = Path.GetFileName(d), Children = kids });
                }
            }
            return result;
        }

        static int Pos(string blob, string file)
        {
            int i = blob.IndexOf(Path.GetFileName(file), StringComparison.OrdinalIgnoreCase);
            return i < 0 ? int.MaxValue : i;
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
