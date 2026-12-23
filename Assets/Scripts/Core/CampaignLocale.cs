using System;
using System.Globalization;
using UnityEngine;

namespace CubeShift.Core
{
    /// <summary>Explicit in-game language preference. Existing and new players start in
    /// English unless they choose Türkçe; switching languages never resets a run.</summary>
    public static class CampaignLocale
    {
        private const string Key = "CubeShift.Interface.Language";
        private static readonly CultureInfo Tr = LoadTurkish();
        private static CultureInfo LoadTurkish()
        {
            try { return CultureInfo.GetCultureInfo("tr-TR"); }
            catch (CultureNotFoundException)
            {
                // Some trimmed runtimes ship invariant culture data only. English
                // startup must not fail, and the Turkish timer must still use a comma.
                var local=(CultureInfo)CultureInfo.InvariantCulture.Clone();
                local.NumberFormat.NumberDecimalSeparator=",";
                local.NumberFormat.NumberGroupSeparator=".";
                return CultureInfo.ReadOnly(local);
            }
        }
        private static bool loaded, turkish;
        public static event Action Changed;

        public static bool IsTurkish
        {
            get
            {
                if (!loaded) { turkish = CampaignPreferences.GetInt(Key, 0) == 1; loaded = true; }
                return turkish;
            }
        }

        public static CultureInfo Culture => IsTurkish ? Tr : CultureInfo.InvariantCulture;
        public static string T(string english, string tr) => IsTurkish && !string.IsNullOrWhiteSpace(tr) ? tr : english ?? string.Empty;
        public static string Upper(string value)
        {
            string text=value??string.Empty;
            if(!IsTurkish)return text.ToUpperInvariant();
            // Turkish dotted/dotless i are distinct even where no Turkish TextInfo exists.
            return Tr.Name.Length==0 ? text.Replace('i','İ').Replace('ı','I').ToUpperInvariant() : text.ToUpper(Tr);
        }

        public static void SetTurkish(bool value)
        {
            if (IsTurkish == value) return;
            turkish = value;
            CampaignPreferences.SetInt(Key, value ? 1 : 0);
            CampaignPreferences.Save();
            Changed?.Invoke();
        }

        internal static void RefreshFromStore() { loaded = false; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void BeginSession() { loaded = false; Changed = null; }
    }
}
