using CubeShift.LevelDesign;
using UnityEngine;

namespace CubeShift.UI
{
    /// <summary>References the actual playable data. No duplicated par values, route diagrams or title tables.</summary>
    public sealed class CampaignAtlas : ScriptableObject
    {
        [SerializeField] private LevelData[] levels;
        private static CampaignAtlas cached;
        public static LevelData Level(int number)
        {
            if (cached == null) cached = Resources.Load<CampaignAtlas>("CubeShift/Atlas");
            return cached != null && cached.levels != null && number > 0 && number <= cached.levels.Length
                ? cached.levels[number - 1] : null;
        }
    }
}
