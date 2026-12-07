using System;
using System.Globalization;

namespace ToolRow
{
    /// <summary>
    /// UI language. Every visible text is written as L.T("Deutsch", "English"), so both versions stay
    /// side by side in the code. "auto" follows the Windows display language (German or else English).
    /// </summary>
    public static class L
    {
        public static readonly string[] Keys = { "auto", "de", "en" };
        public static string[] Names
        {
            get { return new[] { T("Automatisch (Sprache von Windows)", "Automatic (Windows display language)"), "Deutsch", "English" }; }
        }

        public static bool En { get; private set; }

        public static void Apply(string setting)
        {
            string s = (setting ?? "auto").ToLowerInvariant();
            if (s == "de") En = false;
            else if (s == "en") En = true;
            else En = !CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("de", StringComparison.OrdinalIgnoreCase);
        }

        public static string T(string de, string en) { return En ? en : de; }

        /// <summary>A name in the quotation marks of the language: „Name“ or “Name”.</summary>
        public static string Q(string s) { return En ? "“" + s + "”" : "„" + s + "“"; }
    }
}
