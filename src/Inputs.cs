using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ToolRow
{
    /// <summary>A screen as the monitor input popup shows it: which input it shows and which it has.</summary>
    public class InputScreen
    {
        public string Device;           // "\\.\DISPLAY1"
        public string Key;              // what its settings are stored under: the name, " #2" for a second screen of the same name
        public string Name, Detail;
        public bool Builtin;
        public bool Ddc;                // answers DDC/CI, so its input can be switched
        public int Current = -1;        // input (VCP 0x60) as the monitor reports it, -1 when unknown
        public bool CapsRead;           // asked for its inputs in this reading (the answer is in Caps, null when it gave none)
        public List<int> Caps;
    }

    /// <summary>The inputs of one screen as the user arranged them (in settings.json: monitors belong to this PC).</summary>
    public class MonitorInputSettings
    {
        public MonitorInputSettings() { Inputs = new List<InputSetting>(); }
        public string Key { get; set; }
        public bool Hidden { get; set; }          // not in the popup (a screen that cannot be switched)
        public bool CapsRead { get; set; }        // asked the monitor for its inputs once: that takes a second or two
        public List<int> Caps { get; set; }
        public List<InputSetting> Inputs { get; set; }
    }

    public class InputSetting
    {
        public int Value { get; set; }
        public string Name { get; set; }          // null: the usual name of the value
        public bool Hidden { get; set; }
    }

    /// <summary>Names of input values (MCCS, VCP code 0x60) and reading a monitor's list of them.</summary>
    public static class InputNames
    {
        /// <summary>What a monitor that does not list its inputs is offered.</summary>
        public static readonly int[] Defaults = { 0x0F, 0x10, 0x11, 0x12, 0x1B };

        public static string Hex(int v) { return "0x" + v.ToString("X2"); }

        public static string Std(int v)
        {
            switch (v)
            {
                case 0x01: return "VGA 1";
                case 0x02: return "VGA 2";
                case 0x03: return "DVI 1";
                case 0x04: return "DVI 2";
                case 0x05: return "Composite 1";
                case 0x06: return "Composite 2";
                case 0x07: return "S-Video 1";
                case 0x08: return "S-Video 2";
                case 0x0C: return "Component 1";
                case 0x0D: return "Component 2";
                case 0x0E: return "Component 3";
                case 0x0F: return "DisplayPort 1";
                case 0x10: return "DisplayPort 2";
                case 0x11: return "HDMI 1";
                case 0x12: return "HDMI 2";
                case 0x1B: return "USB-C";        // not in the standard, but what Dell, HP and others use
                default: return L.T("Eingang ", "Input ") + Hex(v);
            }
        }

        public static string Of(InputSetting i) { return string.IsNullOrWhiteSpace(i.Name) ? Std(i.Value) : i.Name.Trim(); }

        /// <summary>"0x13", "13", "hdmi2", "dp1", "usbc" …; false for anything else.</summary>
        public static bool TryParse(string s, out int v)
        {
            v = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            string n = Regex.Replace(s.Trim().ToLowerInvariant(), "[^a-z0-9]", "");
            switch (n)
            {
                case "dp": case "dp1": case "displayport": case "displayport1": v = 0x0F; return true;
                case "dp2": case "displayport2": v = 0x10; return true;
                case "hdmi": case "hdmi1": v = 0x11; return true;
                case "hdmi2": v = 0x12; return true;
                case "usbc": case "typec": v = 0x1B; return true;
            }
            string h = n.StartsWith("0x") ? n.Substring(2) : n;
            return int.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) && v > 0 && v <= 0xFF;
        }

        /// <summary>"…vcp(02 04 … 60( 1B 0F 11) 62 …)…"  →  [0x1B, 0x0F, 0x11]; null when the list does not say.</summary>
        public static List<int> ParseCaps(string caps)
        {
            if (string.IsNullOrEmpty(caps)) return null;
            int vcp = caps.IndexOf("vcp(", StringComparison.OrdinalIgnoreCase);
            if (vcp < 0) return null;
            var m = new Regex(@"(?<![0-9A-Fa-f])60\s*\(([0-9A-Fa-f\s]*)\)").Match(caps, vcp);
            if (!m.Success) return null;
            var list = new List<int>();
            foreach (var t in m.Groups[1].Value.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int v;
                if (int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) && v > 0 && !list.Contains(v)) list.Add(v);
            }
            return list.Count > 0 ? list : null;
        }

        /// <summary>
        /// Fills a screen's list the first time (from the monitor's own list, else the usual inputs) and adds the input it
        /// shows when that is missing: some monitors (Samsung) report values of their own. True when something changed.
        /// </summary>
        public static bool Ensure(MonitorInputSettings e, InputScreen s)
        {
            bool changed = false;
            if (e.Inputs == null) e.Inputs = new List<InputSetting>();
            if (e.Inputs.Count == 0)
            {
                foreach (int v in e.Caps ?? new List<int>(Defaults)) e.Inputs.Add(new InputSetting { Value = v });
                changed = true;
            }
            if (s.Current > 0 && !e.Inputs.Exists(i => i.Value == s.Current))
            {
                e.Inputs.Add(new InputSetting { Value = s.Current, Name = L.T("Aktueller Eingang", "Current input") + " (" + Hex(s.Current) + ")" });
                changed = true;
            }
            return changed;
        }
    }
}
