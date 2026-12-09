using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

// the version of ToolRow: change it here for every release (the tag on GitHub is "v" + this)
[assembly: AssemblyTitle("ToolRow")]
[assembly: AssemblyProduct("ToolRow")]
[assembly: AssemblyDescription("A bar of icons for programs, files, folders and websites, like the old taskbar toolbar")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]
[assembly: AssemblyInformationalVersion("1.3.0")]

namespace ToolRow
{
    /// <summary>
    /// The version of ToolRow and whether a newer one is out. It asks GitHub for the latest release (at most once a day,
    /// only when the setting is on) and sends nothing but the usual request: no ID, no data about the PC.
    /// </summary>
    public static class Updates
    {
        public const string ReleasesUrl = "https://github.com/madmus2025/ToolRow/releases";
        const string LatestApi = "https://api.github.com/repos/madmus2025/ToolRow/releases/latest";

        public static Version Current
        {
            get { var v = Assembly.GetExecutingAssembly().GetName().Version; return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
        }

        public static string CurrentText { get { return Current.ToString(3); } }

        /// <summary>"v1.3.0" or "1.3" → the version; null for anything else.</summary>
        public static Version Parse(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            string t = tag.Trim().TrimStart('v', 'V');
            Version v;
            if (!Version.TryParse(t, out v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }

        /// <summary>True if the tag names a newer version than this one.</summary>
        public static bool IsNewer(string tag)
        {
            Version v = Parse(tag);
            return v != null && v > Current;
        }

        /// <summary>The tag of the latest release ("v1.3.0"). Blocks for up to 15 seconds: not on the UI thread.</summary>
        public static string FetchLatestTag()
        {
            // a program built without a target framework talks TLS 1.0 by default, which GitHub refuses
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;   // TLS 1.2
            var req = (HttpWebRequest)WebRequest.Create(LatestApi);
            req.UserAgent = "ToolRow-update-check";              // GitHub needs a user agent; no version or PC details
            req.Accept = "application/vnd.github+json";
            req.Timeout = 15000; req.ReadWriteTimeout = 15000;
            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                var json = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r.ReadToEnd());
                object tag;
                return json != null && json.TryGetValue("tag_name", out tag) ? tag as string : null;
            }
        }
    }

    public partial class App
    {
        Timer updateTimer;
        bool updateChecking;
        /// <summary>Runs when a check is done (the settings dialog shows the result): null = no answer from GitHub.</summary>
        public event Action<string> UpdateChecked;

        /// <summary>The version GitHub named last, if it is newer than this one ("v1.4.0"); else null.</summary>
        public string NewerVersion
        {
            get { return Updates.IsNewer(Settings.UpdateLatest) ? Settings.UpdateLatest.TrimStart('v', 'V') : null; }
        }

        /// <summary>First look a minute after the start (logon is busy enough, the network may not be up), then every few hours.</summary>
        void StartUpdateTimer()
        {
            updateTimer = new Timer { Interval = 60 * 1000 };
            updateTimer.Tick += delegate { updateTimer.Interval = 3 * 60 * 60 * 1000; CheckForUpdates(false); };
            updateTimer.Start();
        }

        /// <summary>Asks GitHub for the latest release: on its own once a day when the setting is on, or right now from the settings.</summary>
        public void CheckForUpdates(bool now)
        {
            if (updateChecking) return;
            if (!now)
            {
                if (!Settings.UpdateCheck) return;
                DateTime last;
                if (DateTime.TryParse(Settings.UpdateLastCheck, null, System.Globalization.DateTimeStyles.RoundtripKind, out last)
                    && (DateTime.UtcNow - last).TotalHours < 20) return;
            }
            updateChecking = true;
            var t = new Thread(() =>
            {
                string tag = null;
                try { tag = Updates.FetchLatestTag(); }
                catch (Exception ex) { if (now) Log("Update check: " + ex.Message); }
                Post(() => UpdateResult(tag, now));
            }) { IsBackground = true, Name = "ToolRow.Updates" };
            t.Start();
        }

        void UpdateResult(string tag, bool now)
        {
            updateChecking = false;
            if (tag != null)
            {
                Settings.UpdateLastCheck = DateTime.UtcNow.ToString("o");
                Settings.UpdateLatest = tag;
                SaveSettings();
                // tell once per new version, not every day
                if (Updates.IsNewer(tag) && !string.Equals(Settings.UpdateNotified, tag, StringComparison.OrdinalIgnoreCase) && !now)
                {
                    Settings.UpdateNotified = tag;
                    SaveSettings();
                    string v = tag.TrimStart('v', 'V');
                    Notify(L.T("ToolRow " + v + " ist da (du hast " + Updates.CurrentText + "). Klicken öffnet die Download-Seite.",
                               "ToolRow " + v + " is out (you have " + Updates.CurrentText + "). Click to open the download page."),
                           ToolTipIcon.Info, OpenReleasesPage);
                }
            }
            var h = UpdateChecked;
            if (h != null) h(tag);
        }

        public void OpenReleasesPage()
        {
            StartProcess(new ProcessStartInfo(Updates.ReleasesUrl) { UseShellExecute = true }, "GitHub");
        }
    }
}
