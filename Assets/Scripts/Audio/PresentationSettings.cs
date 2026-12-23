using System;
using UnityEngine;

namespace CubeShift.Core
{
    /// <summary>One setting for camera motion, UI animation, tile flashes and optional particles.</summary>
    public static class PresentationSettings
    {
        private const string Key = "CubeShift.Accessibility.ReducedEffects";
        private static bool loaded, reduced;
        public static event Action<bool> ReducedEffectsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache()
        {
            loaded = false;
            ReducedEffectsChanged = null;
        }

        public static bool ReducedEffects
        {
            get
            {
                if (!loaded) { reduced = CubeShift.Audio.AudioValues.ReadToggle(CampaignPreferences.GetInt(Key, 0)); loaded = true; }
                return reduced;
            }
            set
            {
                if (ReducedEffects == value) return;
                reduced = value;
                CampaignPreferences.SetInt(Key, value ? 1 : 0);
                CampaignPreferences.Save();
                ReducedEffectsChanged?.Invoke(value);
            }
        }
    }
}
